namespace Engine.World;

/// <summary>How a terrain tells which of its tiles are rock, as light meets them (<see cref="Terrain.RockToldBy"/>).</summary>
public enum RockTold
{
    /// <summary>By each tile's kind: a solid tile is rock and an open one is not, and all a tile's picture draws is its rock.</summary>
    ByKind,

    /// <summary>
    /// By how the room shows its tile pictures (<see cref="RockByPictures"/>): for tiles drawn without regard to what
    /// they are, where a wall a player walks through is drawn as the wall beside it and a wall that holds them is drawn
    /// as the open.
    /// </summary>
    ByPictures,
}

/// <summary>
/// What of a room's tiles is rock, told from how the room shows its tile pictures: one way of answering, for a game
/// whose tiles do not say (<see cref="RockTold.ByPictures"/>).
/// </summary>
/// <remarks>
/// A picture of rock is one the room shows mostly on its solid tiles: a false wall is a few open tiles showing the
/// walls' pictures. A picture the room shows mostly in the open is the open's, not rock, wherever it lies. A tile
/// picture is taken as drawn of pieces half a tile square, and a piece the room shows mostly on its open tiles is the
/// room's wall wherever it lies, as such a picture is: the dark of a cave drawn in a quarter of a rough ledge's tile
/// beside its rock is that wall, and takes light as the wall beside it does (#4334, #4398). A piece counts the same
/// turned any way.
/// </remarks>
internal sealed class RockByPictures
{
    private readonly TileDefinition[] _tiles;
    private readonly int _tileSize;
    private readonly int _pieceSize;
    private readonly Func<string, byte[]> _colours;
    private readonly HashSet<string> _rock;
    private HashSet<string>? _wallPieces;

    /// <summary>
    /// The rock of a layout whose tiles, its patches' with them, are <paramref name="tiles"/>: those no block covers
    /// past its first. A picture's pixels, a tile's size, row by row, four bytes each, are read with
    /// <paramref name="colours"/>, when a picture's rock is first asked. An open tile showing a picture of
    /// <paramref name="notRockWhenOpen"/> is drawn over, and does not count.
    /// </summary>
    public RockByPictures(IEnumerable<TileDefinition> tiles, int tileSize, Func<string, byte[]> colours, IReadOnlyCollection<string> notRockWhenOpen)
    {
        _tiles = [.. tiles];
        _tileSize = tileSize;
        _pieceSize = tileSize / 2;
        _colours = colours;
        _rock = [.. _tiles
            .Where(tile => tile.Picture.Length > 0 && tile.Kind is TileKind.Solid or TileKind.Empty)
            .Where(tile => !(tile.Kind == TileKind.Empty && notRockWhenOpen.Contains(tile.Picture)))
            .GroupBy(tile => tile.Picture)
            .Where(shown => shown.Count(tile => tile.Kind == TileKind.Solid) > shown.Count(tile => tile.Kind == TileKind.Empty))
            .Select(shown => shown.Key)];
    }

    /// <summary>
    /// Whether the room has any picture of rock: one with none, every tile showing one plain picture and the room drawn
    /// by its floor and backdrop, tells its rock by its solid tiles alone.
    /// </summary>
    public bool Any => _rock.Count > 0;

    /// <summary>Whether <paramref name="picture"/> is a picture of rock.</summary>
    public bool Shows(string picture) => _rock.Contains(picture);

    /// <summary>
    /// Which of a tile picture's pixels draw rock, row by row: those of <paramref name="drawn"/>, save those of a piece
    /// of the room's wall.
    /// </summary>
    public bool[] RockOf(string picture, bool[] drawn)
    {
        HashSet<string> wall = _wallPieces ??= WallPieces();
        bool[] rock = (bool[])drawn.Clone();
        byte[] colours = _colours(picture);
        for (int top = 0; top < _tileSize; top += _pieceSize)
        {
            for (int left = 0; left < _tileSize; left += _pieceSize)
            {
                if (PieceOf(colours, left, top) is not { } piece || !wall.Contains(piece))
                    continue;
                for (int y = top; y < top + _pieceSize; y++)
                {
                    for (int x = left; x < left + _pieceSize; x++)
                        rock[y * _tileSize + x] = false;
                }
            }
        }

        return rock;
    }

    /// <summary>The pieces the layout shows on more open tiles than solid ones and slopes, each tile counting each of its pieces once.</summary>
    private HashSet<string> WallPieces()
    {
        var shown = new Dictionary<string, (int Open, int Rock)>();
        var pieces = new Dictionary<string, string?[]>();
        int across = _tileSize / _pieceSize;
        foreach (TileDefinition tile in _tiles)
        {
            if (tile.Picture.Length == 0 || tile.Kind is not (TileKind.Empty or TileKind.Solid or TileKind.Slope))
                continue;
            if (!pieces.TryGetValue(tile.Picture, out string?[]? ofPicture))
            {
                byte[] colours = _colours(tile.Picture);
                ofPicture = [.. Enumerable.Range(0, across * across).Select(at => PieceOf(colours, at % across * _pieceSize, at / across * _pieceSize))];
                pieces[tile.Picture] = ofPicture;
            }

            foreach (string? piece in ofPicture)
            {
                if (piece is null)
                    continue;
                (int open, int rock) = shown.GetValueOrDefault(piece);
                shown[piece] = tile.Kind == TileKind.Empty ? (open + 1, rock) : (open, rock + 1);
            }
        }

        return [.. shown.Where(piece => piece.Value.Open > piece.Value.Rock).Select(piece => piece.Key)];
    }

    /// <summary>
    /// The piece of a tile picture whose top left pixel is at <paramref name="left"/> and <paramref name="top"/>, as it
    /// looks turned whichever of the four ways (as drawn, mirrored, flipped, both) reads first, so a piece turned is the
    /// same piece; none for a piece wholly clear.
    /// </summary>
    private string? PieceOf(byte[] colours, int left, int top)
    {
        string? least = null;
        bool anyDrawn = false;
        var looks = new char[_pieceSize * _pieceSize * 8];
        foreach ((bool mirrored, bool flipped) in Turns)
        {
            // Each pixel as its four bytes, red, green, blue and clearness, in hex.
            int written = 0;
            for (int y = 0; y < _pieceSize; y++)
            {
                for (int x = 0; x < _pieceSize; x++)
                {
                    int i = ((top + (flipped ? _pieceSize - 1 - y : y)) * _tileSize + left + (mirrored ? _pieceSize - 1 - x : x)) * 4;
                    anyDrawn |= colours[i + 3] >= Terrain.DrawnAlpha;
                    for (int part = 0; part < 4; part++)
                    {
                        looks[written++] = Hex[colours[i + part] >> 4];
                        looks[written++] = Hex[colours[i + part] & 0xF];
                    }
                }
            }

            if (least is null || looks.AsSpan().SequenceCompareTo(least) < 0)
                least = new string(looks);
        }

        return anyDrawn ? least : null;
    }

    /// <summary>The four ways a piece may be turned: as drawn, mirrored, flipped, both.</summary>
    private static readonly (bool Mirrored, bool Flipped)[] Turns = [(false, false), (true, false), (false, true), (true, true)];

    private const string Hex = "0123456789abcdef";
}
