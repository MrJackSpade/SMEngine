using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>A cell of an area's map as a look sees it (<see cref="SeenMap"/>, #5461).</summary>
/// <param name="Column">Its column on the map.</param>
/// <param name="Row">Its row on the map.</param>
/// <param name="Secret">Whether it shows only once explored, never because a station revealed the map.</param>
/// <param name="Explored">Whether the player has been in it.</param>
/// <param name="Revealed">Whether a station has revealed it, whether or not the player has been in it.</param>
/// <param name="Picture">The picture that holds what the map draws it as, explored or not as it is now, by its path: its walls are the lightest in it, and where nothing is the picture is clear. For a cell whose small picture is one of the map's turned, it is a picture of that piece alone, turned.</param>
/// <param name="PictureX">How far across that picture the cell's own, a tile's size, begins.</param>
/// <param name="PictureY">How far down that picture it begins.</param>
/// <param name="Walled">The ways out of it that are walled up, whose gaps the map draws closed; none in the world as it was made.</param>
[ModRecord("map_cell")]
public sealed record MapCell(int Column, int Row, bool Secret, bool Explored, bool Revealed, string Picture, int PictureX, int PictureY, IReadOnlyList<MapGap> Walled);

/// <summary>The gap of a way out of a cell of a map (<see cref="MapCell"/>) that is walled up: the map draws over it the wall's pixel just before it.</summary>
/// <param name="Edge">The edge of the cell it is in.</param>
/// <param name="From">How many pixels along the edge it begins, from its left or its top.</param>
/// <param name="Length">How many pixels long it is.</param>
[ModRecord("map_gap")]
public sealed record MapGap(AreaCellEdge Edge, int From, int Length);
