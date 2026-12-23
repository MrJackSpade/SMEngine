using Godot;

namespace Engine.World;

/// <summary>
/// What an area's map needs of a door as its room's scene gives it (<see cref="AuthoredExit"/>), to draw its half and
/// its gap where a world is laid out anew (<see cref="AreaMaps"/>). A game's doors say it of themselves.
/// </summary>
public interface IDoorOnMap
{
    /// <summary>The door.</summary>
    ExitRef Ref { get; }

    /// <summary>The exit it leads to as authored; null for a way in alone.</summary>
    ExitRef? LeadsTo { get; }

    /// <summary>Whether a cap stands at it as authored.</summary>
    bool HasCaps { get; }

    /// <summary>The edge of its cell it leaves by, where the map draws its half and its gap.</summary>
    AreaCellEdge Edge { get; }

    /// <summary>The cell of its room's map it stands in, of cells of <paramref name="cellSize"/>.</summary>
    /// <param name="cellSize">How many of the room's pixels a map cell covers, across and down.</param>
    Vector2I CellAt(Vector2I cellSize);

    /// <summary>The cell of its room's map it is left from, of cells of <paramref name="cellSize"/>: the one its room is on the side of.</summary>
    /// <param name="cellSize">How many of the room's pixels a map cell covers, across and down.</param>
    Vector2I LeftFrom(Vector2I cellSize);
}
