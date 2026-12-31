using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.World;

public partial class Terrain
{
    /// <summary>
    /// Whether a body could pass through the tile at <paramref name="column"/> and <paramref name="row"/>: open space, a
    /// slope, or a block that is not solid now or gives way when stood on. A tile past the terrain's edges is not.
    /// </summary>
    /// <param name="column">How many tiles from the room's left, the first being 0.</param>
    /// <param name="row">How many tiles from the room's top, the first being 0.</param>
    public bool IsPassable(int column, int row)
    {
        if (row < 0 || column < 0 || row >= _tiles.Length || column >= _tiles[row].Length)
            return false;
        if (_blockAt[row][column] is { } block)
            return IsPassable(block);
        return _tiles[row][column].Kind != TileKind.Solid;
    }

    /// <summary>The kind of the block that covers the tile at the pixel <paramref name="x"/>, <paramref name="y"/>; none outside the room or where no block covers it.</summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    internal BlockType? BlockTypeAtPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return null;
        return _blockAt[y / TileSize][x / TileSize]?.Type;
    }

    /// <summary>Whether a body could pass through <paramref name="block"/> now: one not solid now, or that gives way when stood on.</summary>
    /// <param name="block">The block, asked whether it is solid now and whether its type breaks when stood on.</param>
    public static bool IsPassable(Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return !block.IsSolid || block.Type.BreaksWhenStoodOn;
    }

    /// <summary>
    /// How many times the tiles in place have changed: the layout loaded, a patch come or gone. What follows the tiles,
    /// though not the state of their blocks, is out of date when it has grown.
    /// </summary>
    public int TileChanges { get; private set; }

    /// <inheritdoc/>
    public bool IsSolidIn(PixelRect rect, SlopeTreatment slopes)
    {
        if (rect.IsEmpty)
            return false;
        if (rect.Left < 0 || rect.Top < 0 || rect.Right > WidthInPixels || rect.Bottom > HeightInPixels)
            return true;

        int size = TileSize;
        for (int row = rect.Top / size; row <= (rect.Bottom - 1) / size; row++)
        {
            for (int column = rect.Left / size; column <= (rect.Right - 1) / size; column++)
            {
                // A tile a block covers is as solid as the block, whatever it is itself: a block of several tiles
                // covers tiles that are laid as open space.
                if (_blockAt[row][column] is { } block)
                {
                    if (Stands(block))
                        return true;
                    continue;
                }

                TileDefinition tile = _tiles[row][column];
                switch (tile.Kind)
                {
                    case TileKind.Empty:
                    case TileKind.Block:
                        break;
                    case TileKind.Solid:
                        return true;
                    case TileKind.Slope:
                        if (SlopeStops(tile, column, row, rect, slopes))
                            return true;
                        break;
                    default:
                        throw new InvalidOperationException($"Undefined tile kind {tile.Kind}.");
                }
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public EdgeStop StopsEdge(PixelRect edge, int across, int down, SlopeTreatment slopes, bool fromRight = false)
    {
        if (edge.IsEmpty)
            return EdgeStop.None;
        int size = TileSize;
        if (down != 0)
        {
            int y = edge.Top, row = TileOf(y, size), top = row * size;
            int middle = edge.Left + edge.Width / 2;
            int firstColumn = TileOf(edge.Left, size), lastColumn = TileOf(edge.Right - 1, size);
            for (int offset = 0; offset <= lastColumn - firstColumn; offset++)
            {
                int column = fromRight ? lastColumn - offset : firstColumn + offset;
                int left = column * size;
                var tile = new PixelRect(left, top, size, size);
                SlopeShape? slope = SlopeOrSolidAt(row, column, out bool solid);
                if (solid)
                    return new EdgeStop(true, down > 0 ? y - top + 1 : top + size - y, false) { Tile = tile };
                if (slope is null || slopes == SlopeTreatment.Ignore || (slope.HoldsMiddle && slopes == SlopeTreatment.IgnoreMiddleHeld))
                    continue;
                if (slope.HoldsMiddle && slopes is SlopeTreatment.ClimbUnderMiddle or SlopeTreatment.WallUnderMiddle)
                {
                    // Only the body's middle column meets such a slope; a floor stops only a move down and a ceiling
                    // only a move up, and each stops a move that would end resting exactly against it as well.
                    if (TileOf(middle, size) != column)
                        continue;
                    int solidPixels = slope.SolidAt(middle - left);
                    if (down > 0 && !slope.FromTop && y >= top + size - solidPixels - 1)
                        return new EdgeStop(true, y - (top + size - solidPixels - 1), true) { Tile = tile };
                    // A ceiling's stop says how far back its surface lies, for a mover that rests against it.
                    if (down < 0 && slope.FromTop && y <= top + solidPixels)
                        return new EdgeStop(true, top + solidPixels - y, true) { Tile = tile };
                    continue;
                }

                int first = Math.Max(edge.Left, left) - left, end = Math.Min(edge.Right, left + size) - left;
                if (slope.IsSolidIn(first, end, y - top, y - top + 1))
                {
                    // A shape cut in steps stops the move at the start of the step it would have ended in, and a move
                    // down onto it leaves the body held as sloped ground holds it.
                    int back = slope.Step > 1 ? BackToStep(slope.Step, y - top, down) : BackOutOf(slope, first, end, y - top, y - top + 1, 0, down);
                    return new EdgeStop(true, back, false)
                    {
                        Tile = tile, PutsOnSlope = down > 0 && slope.Step > 1, BackToTile = down > 0 ? y - top + 1 : top + size - y,
                    };
                }
            }

            return EdgeStop.None;
        }

        int x = edge.Left, tileColumn = TileOf(x, size), tileLeft = tileColumn * size;
        for (int row = TileOf(edge.Top, size); row <= TileOf(edge.Bottom - 1, size); row++)
        {
            SlopeShape? slope = SlopeOrSolidAt(row, tileColumn, out bool solid);
            if (solid)
                return new EdgeStop(true, across > 0 ? x - tileLeft + 1 : tileLeft + size - x, false) { Tile = new PixelRect(tileLeft, row * size, size, size) };

            // To a mover that takes it for a whole wall, sloped ground that holds things up by their middle stops the
            // edge as a solid tile does.
            if (slope is { HoldsMiddle: true } && slopes == SlopeTreatment.WallMiddleHeld)
                return new EdgeStop(true, across > 0 ? x - tileLeft + 1 : tileLeft + size - x, false) { Tile = new PixelRect(tileLeft, row * size, size, size) };

            // Sloped ground that holds things up by their middle stops no move across it.
            if (slope is null || slopes == SlopeTreatment.Ignore ||
                (slope.HoldsMiddle && slopes is SlopeTreatment.IgnoreMiddleHeld or SlopeTreatment.ClimbUnderMiddle or SlopeTreatment.WallUnderMiddle))
                continue;
            int top = row * size;
            int first = Math.Max(edge.Top, top) - top, end = Math.Min(edge.Bottom, top + size) - top;
            if (slope.IsSolidIn(x - tileLeft, x - tileLeft + 1, first, end))
            {
                int back = slope.Step > 1 ? BackToStep(slope.Step, x - tileLeft, across) : BackOutOf(slope, x - tileLeft, x - tileLeft + 1, first, end, across, 0);
                return new EdgeStop(true, back, false)
                {
                    Tile = new PixelRect(tileLeft, top, size, size), BackToTile = across > 0 ? x - tileLeft + 1 : tileLeft + size - x,
                };
            }
        }

        return EdgeStop.None;
    }

    /// <summary>
    /// What a shot meets that leads with <paramref name="edge"/>: a strip one pixel thick lying across its way, tried
    /// where the shot's move ended. The shot is stopped only when every tile the strip lies in stops it, so one that
    /// grazes open space beside a wall flies on, but for a square that stops a shot moving across alone
    /// (<paramref name="stopsAlone"/>), wherever along the strip it lies; and its hit lands on every tile reached, whether it is
    /// stopped or not.
    /// </summary>
    /// <remarks>
    /// A solid tile and an intact solid block stop it. A slope cut in steps stops it where the strip lies in its solid
    /// part. A slope that holds things up by their middle answers only in the tile in line with the shot's own
    /// middle, and by the middle's place within a tile, not the strip's: where that is in the slope's solid part the
    /// shot is stopped whatever the rest of the strip lies in, and the tiles after it along the strip are not
    /// reached. An edge any part of which lies outside the room meets nothing.
    /// </remarks>
    /// <param name="edge">The strip the shot leads with, one pixel thick.</param>
    /// <param name="across">Whether the shot is moving across, its strip a column of pixels; otherwise down or up, its strip a row.</param>
    /// <param name="middleX">The column of the shot's middle.</param>
    /// <param name="middleY">The row of the shot's middle.</param>
    /// <param name="state">What <paramref name="stopsToo"/> is given with each square it is asked of.</param>
    /// <param name="stopsToo">
    /// Says whether a tile's square that the terrain leaves open stops a shot all the same, as a way out of the room
    /// does: open to whoever leaves by it, it is a wall to a shot.
    /// </param>
    /// <param name="stopsAlone">
    /// Says whether a tile's square that the terrain leaves open stops a shot moving across wherever along the strip it lies, as
    /// the cartridge's shootable blocks of a door's cap or a gate do: the shot meets them whatever the rest of the strip lies in.
    /// Moving up or down, such a square stops it as any other does.
    /// </param>
    public ShotEdgeMeeting MeetShotEdge<TState>(PixelRect edge, bool across, int middleX, int middleY, TState state, Func<TState, PixelRect, bool> stopsToo,
        Func<TState, PixelRect, bool> stopsAlone)
    {
        ArgumentNullException.ThrowIfNull(stopsToo);
        ArgumentNullException.ThrowIfNull(stopsAlone);
        bool aloneStops = false;
        if (edge.IsEmpty || edge.Left < 0 || edge.Top < 0 || edge.Right > WidthInPixels || edge.Bottom > HeightInPixels)
            return ShotEdgeMeeting.Nothing;

        int size = TileSize;
        bool everyTileStops = true;

        // Across, the strip lies in one column of tiles and its rows are taken from the top; down, in one row, its
        // columns taken from the left.
        for (int row = edge.Top / size; row <= (edge.Bottom - 1) / size; row++)
        {
            for (int column = edge.Left / size; column <= (edge.Right - 1) / size; column++)
            {
                int left = column * size, top = row * size;
                bool stops;
                if (_blockAt[row][column] is { } block)
                {
                    stops = Stands(block);
                }
                else
                {
                    TileDefinition tile = _tiles[row][column];
                    switch (tile.Kind)
                    {
                        case TileKind.Empty:
                        case TileKind.Block:
                            var square = new PixelRect(left, top, size, size);
                            bool standing = stopsAlone(state, square);
                            aloneStops |= across && standing;
                            stops = standing || stopsToo(state, square);
                            break;
                        case TileKind.Solid:
                            stops = true;
                            break;
                        case TileKind.Slope:
                            SlopeShape slope = tile.Slope ?? throw new InvalidOperationException("A slope tile has no shape.");
                            if (!slope.HoldsMiddle)
                            {
                                stops = slope.IsSolidIn(
                                    Math.Max(edge.Left, left) - left, Math.Min(edge.Right, left + size) - left,
                                    Math.Max(edge.Top, top) - top, Math.Min(edge.Bottom, top + size) - top);
                                break;
                            }

                            bool inLine = across ? TileOf(middleY, size) == row : TileOf(middleX, size) == column;
                            int within = Within(middleX, size), down = Within(middleY, size);
                            if (inLine && slope.IsSolidIn(within, within + 1, down, down + 1))
                            {
                                // The slope's surface ends the strip there: what lies beyond along it is not reached.
                                PixelRect reached = across
                                    ? new PixelRect(edge.Left, edge.Top, edge.Width, Math.Min(edge.Bottom, top + size) - edge.Top)
                                    : new PixelRect(edge.Left, edge.Top, Math.Min(edge.Right, left + size) - edge.Left, edge.Height);
                                return new ShotEdgeMeeting(true, reached);
                            }

                            stops = false;
                            break;
                        default:
                            throw new InvalidOperationException($"Undefined tile kind {tile.Kind}.");
                    }
                }

                everyTileStops &= stops;
            }
        }

        return new ShotEdgeMeeting(everyTileStops || aloneStops, edge);
    }

    /// <summary>Where a pixel column or row lies within its tile, counted from the tile's left or top.</summary>
    /// <param name="pixel">The room's pixel column or row, which may lie before its first.</param>
    /// <param name="size">The width and height of a tile, in pixels.</param>
    private static int Within(int pixel, int size) => ((pixel % size) + size) % size;

    /// <inheritdoc/>
    public int? SlopeRestRow(int x, int y, bool ceiling)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return null;
        int size = TileSize, row = y / size, column = x / size;
        if (SlopeOrSolidAt(row, column, out _) is not { HoldsMiddle: true } slope || slope.FromTop != ceiling)
            return null;
        int solidPixels = slope.SolidAt(x - column * size);
        return ceiling ? row * size + solidPixels : row * size + size - solidPixels - 1;
    }

    /// <summary>The tile row or column a pixel row or column lies in, counted on beyond the room's first for a pixel before it.</summary>
    /// <param name="pixel">The room's pixel column or row, which may lie before its first.</param>
    /// <param name="size">The width and height of a tile, in pixels.</param>
    private static int TileOf(int pixel, int size) => pixel >= 0 ? pixel / size : -((-pixel + size - 1) / size);

    /// <summary>
    /// What stands at a tile for a move tried where it ends: its shape when it is sloped ground, and whether it is
    /// solid all through, as a solid tile, an intact solid block and everything beyond the room are.
    /// </summary>
    /// <param name="row">The tile's row, which may lie outside the room.</param>
    /// <param name="column">The tile's column, which may lie outside the room.</param>
    /// <param name="solid">Whether all of it is solid; false for sloped ground, whose shape says how much is.</param>
    /// <returns>The shape of sloped ground; null for anything else.</returns>
    private SlopeShape? SlopeOrSolidAt(int row, int column, out bool solid)
    {
        solid = false;
        if (row < 0 || column < 0 || row >= Layout.Rows || column >= Layout.Columns)
        {
            solid = true;
            return null;
        }

        if (_blockAt[row][column] is { } block)
        {
            solid = Stands(block);
            return null;
        }

        TileDefinition tile = _tiles[row][column];
        switch (tile.Kind)
        {
            case TileKind.Empty:
            case TileKind.Block:
                return null;
            case TileKind.Solid:
                solid = true;
                return null;
            case TileKind.Slope:
                return tile.Slope ?? throw new InvalidOperationException("A slope tile has no shape.");
            default:
                throw new InvalidOperationException($"Undefined tile kind {tile.Kind}.");
        }
    }

    /// <summary>
    /// How many pixels back, against the way of a move, a strip lying in a sloped tile's solid part comes clear of
    /// it, or out of the tile. The strip is given in the tile's own columns and rows, each range ending just past its
    /// last.
    /// </summary>
    /// <param name="slope">The shape the strip lies in, as wide and tall as a tile.</param>
    /// <param name="firstColumn">The strip's first column in the tile.</param>
    /// <param name="endColumn">The column just past its last.</param>
    /// <param name="firstRow">The strip's first row in the tile.</param>
    /// <param name="endRow">The row just past its last.</param>
    /// <param name="across">The way of a move across: 1 right, -1 left, 0 for a move down or up.</param>
    /// <param name="down">The way of a move down or up: 1 down, -1 up, 0 for a move across.</param>
    private static int BackOutOf(SlopeShape slope, int firstColumn, int endColumn, int firstRow, int endRow, int across, int down)
    {
        int size = slope.Columns;
        for (int back = 1; ; back++)
        {
            int column = firstColumn - across * back, columnEnd = endColumn - across * back;
            int row = firstRow - down * back, rowEnd = endRow - down * back;
            if (column < 0 || columnEnd > size || row < 0 || rowEnd > size || !slope.IsSolidIn(column, columnEnd, row, rowEnd))
                return back;
        }
    }

    /// <summary>
    /// How many pixels back, against the way of a move, an edge lying in a shape cut in steps comes to the start of
    /// the step it lies in: one past the step's first pixel on the side the move came from. <paramref name="at"/> is
    /// the edge's pixel within the tile along the move.
    /// </summary>
    /// <param name="step">The size of the shape's steps, in pixels (<see cref="SlopeShape.Step"/>).</param>
    /// <param name="at">The edge's pixel within the tile, along the move, from the tile's left or top.</param>
    /// <param name="way">The way of the move: above zero right or down, below it left or up.</param>
    private static int BackToStep(int step, int at, int way) => way > 0 ? at % step + 1 : step - at % step;

    /// <inheritdoc/>
    public bool HasSlopeIn(PixelRect rect)
    {
        if (rect.IsEmpty)
            return false;
        int size = TileSize;
        int firstRow = Math.Max(0, rect.Top / size), lastRow = Math.Min(Layout.Rows - 1, (rect.Bottom - 1) / size);
        int firstColumn = Math.Max(0, rect.Left / size), lastColumn = Math.Min(Layout.Columns - 1, (rect.Right - 1) / size);
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                TileDefinition tile = _tiles[row][column];
                if (tile.Kind == TileKind.Slope && SlopeIsSolidIn(tile, column, row, rect))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The shares, in 256ths, that the sloped tiles in the pixel column <paramref name="x"/> between the rows
    /// <paramref name="top"/> and <paramref name="bottom"/> (not included) let through of a move across them on the
    /// ground: one for each such tile that is a floor's and holds things up by its middle, from the top down. One
    /// that lets all of the move through is listed with the rest, by the whole share: the move is counted anew at each
    /// slope, and the counting itself drops what is finer than the slopes count. A ceiling's slope, and one that is a
    /// step or a wall, takes nothing from a move on the ground.
    /// </summary>
    /// <param name="x">The room's pixel column; one outside the room has none.</param>
    /// <param name="top">The first pixel row; the tile it lies in counts whole.</param>
    /// <param name="bottom">The pixel row just past the last.</param>
    public IReadOnlyList<int> GroundSharesIn(int x, int top, int bottom)
    {
        var shares = new List<int>();
        if (x < 0 || x >= WidthInPixels || bottom <= top)
            return shares;
        int size = TileSize, column = x / size;
        int firstRow = Math.Max(0, top / size), lastRow = Math.Min(Layout.Rows - 1, (bottom - 1) / size);
        for (int row = firstRow; row <= lastRow; row++)
        {
            if (_blockAt[row][column] is null && _tiles[row][column] is { Kind: TileKind.Slope, Slope: { HoldsMiddle: true, FromTop: false } slope })
                shares.Add(slope.Share);
        }

        return shares;
    }

    /// <summary>
    /// The share, in 256ths, that the sloped ground at a pixel of the room lets through of a move along it, where that
    /// ground holds things up by their middle, a floor's or a ceiling's; all of the move anywhere else. What crawls
    /// along a floor or ceiling goes across by this share of its speed.
    /// </summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top; only the tile the pixel is in counts, not whether it lies in the solid part.</param>
    public int SlopeShareAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return SlopeShape.WholeShare;
        int size = TileSize, row = y / size, column = x / size;
        return _blockAt[row][column] is null && _tiles[row][column] is { Kind: TileKind.Slope, Slope: { HoldsMiddle: true } slope }
            ? slope.Share
            : SlopeShape.WholeShare;
    }

    /// <summary>Whether a slope tile stops a body covering <paramref name="rect"/>, by the way its mover treats slopes.</summary>
    /// <param name="tile">What stands at the row and column: a slope, with its shape.</param>
    /// <param name="column">The column it stands at, which places its shape in the room.</param>
    /// <param name="row">The row it stands at, which places its shape in the room.</param>
    /// <param name="rect">The body as it would stand, in the room's pixels.</param>
    /// <param name="slopes">How the mover treats slopes: which it meets, and by how much of its body.</param>
    private bool SlopeStops(TileDefinition tile, int column, int row, PixelRect rect, SlopeTreatment slopes)
    {
        bool holdsMiddle = tile.Slope is { HoldsMiddle: true };
        switch (slopes)
        {
            case SlopeTreatment.Ignore:
                return false;
            case SlopeTreatment.IgnoreMiddleHeld when holdsMiddle:
                return false;
            case SlopeTreatment.ClimbUnderMiddle or SlopeTreatment.WallUnderMiddle when holdsMiddle:
                // Only the body's middle column meets the slope.
                return SlopeIsSolidIn(tile, column, row, new PixelRect(rect.Left + rect.Width / 2, rect.Top, 1, rect.Height));
            case SlopeTreatment.WholeUnlessMiddleHeld when !holdsMiddle:
            case SlopeTreatment.Whole:
                return true;
            case SlopeTreatment.Climb:
            case SlopeTreatment.Wall:
            case SlopeTreatment.ClimbUnderMiddle:
            case SlopeTreatment.WallUnderMiddle:
            case SlopeTreatment.IgnoreMiddleHeld:
            case SlopeTreatment.WallMiddleHeld:
            case SlopeTreatment.WholeUnlessMiddleHeld:
                return SlopeIsSolidIn(tile, column, row, rect);
            default:
                throw new InvalidOperationException($"Undefined way {slopes} of treating slopes.");
        }
    }

    /// <summary>Whether a slope tile has a solid pixel inside a rectangle of the room.</summary>
    /// <param name="tile">What stands at the row and column: a slope, with its shape.</param>
    /// <param name="column">The column it stands at, which places its shape in the room.</param>
    /// <param name="row">The row it stands at, which places its shape in the room.</param>
    /// <param name="rect">The rectangle, in the room's pixels; only what of it lies over the tile counts.</param>
    private bool SlopeIsSolidIn(TileDefinition tile, int column, int row, PixelRect rect)
    {
        SlopeShape shape = tile.Slope ?? throw new InvalidOperationException("A slope tile has no shape.");
        int size = TileSize;
        int left = column * size, top = row * size;
        return shape.IsSolidIn(
            Math.Max(rect.Left, left) - left, Math.Min(rect.Right, left + size) - left,
            Math.Max(rect.Top, top) - top, Math.Min(rect.Bottom, top + size) - top);
    }
}
