using Engine.Mods;
using Engine.World;

namespace Engine.Looks;

/// <summary>
/// The map of the area the player is in as a look sees it (#5461): its cells as the game's own map has them, where the room lies on it
/// and where the player is, and nothing to change. It is read of the map the game shows and of what the player has explored as it is
/// asked, so it follows a world laid out anew; <paramref name="map"/> gives that map.
/// </summary>
[ModKind("seen_map", ForLooks = true)]
public sealed partial class SeenMap(Room room, Func<Area> map) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => room;

    /// <summary>How much of a room a cell takes across, in the room's pixels.</summary>
    [ForMods]
    internal int CellWidth => room.MapCellSize.X;

    /// <summary>How much of a room a cell takes down, in the room's pixels.</summary>
    [ForMods]
    internal int CellHeight => room.MapCellSize.Y;

    /// <summary>How many pixels across and down a cell's picture is.</summary>
    [ForMods]
    internal int TileSize => map().TileSize;

    /// <summary>The column of the cell the room's top left corner lies at.</summary>
    [ForMods]
    internal int RoomColumn => room.Place.MapCell.X;

    /// <summary>The row of the cell the room's top left corner lies at.</summary>
    [ForMods]
    internal int RoomRow => room.Place.MapCell.Y;

    /// <summary>The column of the cell the player is in.</summary>
    [ForMods]
    internal int PlayerColumn => RoomColumn + room.Player.Position.X.Whole / room.MapCellSize.X;

    /// <summary>The row of the cell the player is in.</summary>
    [ForMods]
    internal int PlayerRow => RoomRow + room.Player.Position.Y.Whole / room.MapCellSize.Y;

    /// <summary>The cells of the map, those the player has not found among them, as each is now. The whole list is made each time it is asked for: ask once, as what you show begins, and keep it.</summary>
    [ForMods]
    internal IReadOnlyList<MapCell> Cells
    {
        get
        {
            Area area = map();
            Core.Progress progress = room.Session.Progress;
            var cells = new MapCell[area.Cells.Count];
            for (int at = 0; at < cells.Length; at++)
            {
                AreaCell cell = area.Cells[at];
                AreaPart part = area.PartAt(cell.Place);
                Godot.Vector2I own = part.OwnPlace(cell.Place);
                bool explored = progress.IsExplored(part.Area, own.X, own.Y);
                AreaSheet sheet = cell.Sheet;
                (string drawnFrom, Godot.Vector2I picture) = sheet.ShownAlone(explored || sheet.UnexploredSheet.Length == 0 ? sheet.Sheet : sheet.UnexploredSheet, cell.Shows);
                cells[at] = new MapCell(
                    cell.Place.X, cell.Place.Y, cell.Secret, explored,
                    !cell.Secret && part.RevealedBy.Length > 0 && progress.Has(part.RevealedBy),
                    drawnFrom, picture.X, picture.Y,
                    [.. cell.Walled.Select(edge => sheet.Doorway is { } doorway ? new MapGap(edge, doorway.From, doorway.Length)
                        : throw new InvalidOperationException($"The cell at column {cell.Place.X}, row {cell.Place.Y} is walled up, and its sheet {sheet.Sheet} gives no doorway to close."))]);
            }

            return cells;
        }
    }
}
