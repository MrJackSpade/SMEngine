using Godot;

namespace Engine.World;

/// <summary>
/// The sheets of small pictures one area's map is drawn from: the explored pictures, and those of cells not yet
/// explored, of the cell the player is in and of where each picture shows its fill, all laid out alike. Each cell and
/// marker of a map says which sheets draw it (<see cref="AreaCell.Sheet"/>), so that a map made of rooms from several
/// areas draws each in its own. Two are the same when they name the same pictures of the same size.
/// </summary>
public sealed class AreaSheet : IEquatable<AreaSheet>
{
    /// <summary>The column and row on the sheets of each small picture, by its name.</summary>
    private readonly IReadOnlyDictionary<string, Vector2I> _tiles;

    /// <summary>How each small picture that is turned in itself is turned from the way the sheets have it, by its name.</summary>
    private readonly IReadOnlyDictionary<string, Content.PictureTurn> _turns;

    /// <summary>
    /// The sheets, and where on them each small picture is, by its name; and where a way's gap lies along each edge of a
    /// small picture (<paramref name="doorway"/>), null for pictures whose ways are never walled up.
    /// </summary>
    /// <param name="sheet">The picture of the explored small pictures, by its path within the assets tree.</param>
    /// <param name="unexploredSheet">The picture of those of cells not yet explored; empty for none.</param>
    /// <param name="hereSheet">The picture of those of the cell the player is in; empty for none.</param>
    /// <param name="fillSheet">The picture of where each shows its fill.</param>
    /// <param name="tileSize">The width and height of one small picture, in pixels.</param>
    /// <param name="tiles">The column and row of each small picture, by its name.</param>
    /// <param name="doorway">How many pixels along the edge the gap begins, and how long it is.</param>
    /// <param name="turns">How each small picture that is turned in itself is turned, by its name; null where none is.</param>
    /// <exception cref="InvalidDataException">The tile size is not a positive number of pixels, or the gap does not lie within an edge with wall before it.</exception>
    public AreaSheet(
        string sheet, string unexploredSheet, string hereSheet, string fillSheet, int tileSize, IReadOnlyDictionary<string, Vector2I> tiles,
        (int From, int Length)? doorway = null, IReadOnlyDictionary<string, Content.PictureTurn>? turns = null)
    {
        _turns = turns ?? new Dictionary<string, Content.PictureTurn>();
        ArgumentNullException.ThrowIfNull(tiles);
        if (tileSize <= 0)
            throw new InvalidDataException($"The sheet {sheet} gives its tile size as {tileSize}, where it must be a positive number of pixels.");
        if (doorway is { } gap && (gap.From < 1 || gap.Length < 1 || gap.From + gap.Length > tileSize))
            throw new InvalidDataException($"The sheet {sheet} gives its doorway as {gap.Length} pixels from {gap.From}, which is not within an edge of {tileSize} with wall before it.");
        (Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, _tiles, Doorway) = (sheet, unexploredSheet, hereSheet, fillSheet, tileSize, tiles, doorway);
    }

    /// <summary>
    /// Where a way's gap lies in the wall along each edge of a small picture: from how many pixels along it, and how many
    /// long (#4933); null for pictures whose ways are never walled up. A cell walled up on an edge (<see cref="AreaCell.Walled"/>)
    /// has the gap drawn closed, with the wall's pixel before it.
    /// </summary>
    public (int From, int Length)? Doorway { get; }

    /// <summary>The picture, in the assets tree, holding the map's small pictures in a grid.</summary>
    public string Sheet { get; }

    /// <summary>The picture holding the small pictures of cells not yet explored; empty when those are the explored ones, dimmed.</summary>
    public string UnexploredSheet { get; }

    /// <summary>The picture holding the small pictures of the cell the player is in; empty when that cell is not shown differently.</summary>
    public string HereSheet { get; }

    /// <summary>
    /// The picture holding where each small picture shows its fill, white there and clear elsewhere: a cell whose fill
    /// shows in a colour of its own (<see cref="AreaCell.Fill"/>) has it laid over its picture in that colour.
    /// </summary>
    public string FillSheet { get; }

    /// <summary>The width and height of one small picture, in pixels.</summary>
    public int TileSize { get; }

    /// <inheritdoc/>
    public bool Equals(AreaSheet? other) =>
        other is not null && (Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, Doorway) == (other.Sheet, other.UnexploredSheet, other.HereSheet, other.FillSheet, other.TileSize, other.Doorway);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as AreaSheet);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, Doorway);

    /// <summary>Whether the sheets have a small picture named <paramref name="shows"/>.</summary>
    /// <param name="shows">The small picture's name.</param>
    public bool Has(string shows) => _tiles.ContainsKey(shows);

    /// <summary>
    /// How the small picture named <paramref name="shows"/> is turned in itself from the way the sheets have it (#5556): one
    /// drawing on the sheets serves every name that is it turned.
    /// </summary>
    /// <param name="shows">The small picture's name.</param>
    public Content.PictureTurn TurnOf(string shows) => _turns.TryGetValue(shows, out Content.PictureTurn turn) ? turn : Content.PictureTurn.None;

    /// <summary>
    /// The small picture named <paramref name="shows"/> as a picture and a place in it, from <paramref name="sheet"/>, one of
    /// the sheets' pictures: the sheet and where the small picture lies on it, or, for one turned in itself, the picture
    /// of that piece turned (<see cref="Content.PictureNames.Piece"/>), from its corner. It is what something told of a cell
    /// that draws pieces of pictures as they are is told.
    /// </summary>
    /// <param name="sheet">One of the sheets' pictures, by its path.</param>
    /// <param name="shows">The small picture's name.</param>
    public (string Picture, Vector2I At) ShownAlone(string sheet, string shows)
    {
        Rect2I place = PictureOf(shows);
        return TurnOf(shows) is var turn && turn != Content.PictureTurn.None ? (Content.PictureNames.Piece(sheet, place, turn), Vector2I.Zero) : (sheet, place.Position);
    }

    /// <summary>Where on the sheets the small picture named <paramref name="shows"/> is, in pixels, as the sheets have it.</summary>
    /// <param name="shows">The small picture's name.</param>
    /// <exception cref="KeyNotFoundException">The sheets have no picture of that name.</exception>
    public Rect2I PictureOf(string shows)
    {
        Vector2I tile = _tiles[shows];
        return new Rect2I(tile.X * TileSize, tile.Y * TileSize, TileSize, TileSize);
    }
}
