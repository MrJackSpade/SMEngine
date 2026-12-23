using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// How far across and down the camera could ever show of a room from where the player can now get: what a display
/// larger than the standard screen may show without showing what lies behind a wall the player cannot yet pass.
/// Presentation alone.
/// The room has one and brings it up to date each time it shows itself.
/// </summary>
/// <remarks>
/// Where the player can get is the room's tiles a body could pass through, reached from the tile the player is in:
/// open space, slopes, and blocks that are not solid or that give way when stood on. A block a weapon breaks is a wall
/// until it is broken. The camera keeps the player at a place in its view (<see cref="Room.PlayerInView"/>, the height
/// <see cref="Room.ViewAboveWhileRising"/> and <see cref="Room.ViewAboveOtherwise"/> above them), so from each such
/// tile it could show so much either way; at the camera's height, the reach is the widest of that over the tiles it
/// could be showing from. Should the camera ever show more than the reach allows, the reach was wrong for the room: it
/// says so, in full, once, and allows everything until the room is left, so a wrong reach can never hold the display
/// against the camera.
/// </remarks>
public sealed class ViewReach
{
    /// <summary>The terrain the player finds a way through, asked which of its tiles a body could pass.</summary>
    private readonly Terrain _terrain;

    /// <summary>The room's name, for what is said when the reach is found wrong.</summary>
    private readonly string _room;

    /// <summary>Whether the player can get to each of the room's tiles, row by row, as last found.</summary>
    private bool[] _reached = [];

    /// <summary>The cells reached whose neighbours have yet to be looked at, by their places row by row; empty but while the reach is being found.</summary>
    private readonly Queue<int> _waiting = new();

    /// <summary>
    /// For each row, the first and last columns reached in it, and for each column, the first and last rows: all that
    /// how far the camera could show either way reads of where the player can get, so it reads no more than a row or a
    /// column of the room for each (#4439). A row or column with none reached has its first past its last.
    /// </summary>
    private (int First, int Last)[] _rowSpans = [], _columnSpans = [];

    /// <summary>How many tiles lie across the room.</summary>
    private int _columns;

    /// <summary>How many tiles lie down the room.</summary>
    private int _rows;

    /// <summary>The width and height of a tile, in pixels.</summary>
    private int _size;

    /// <summary>How many pixels from the view's left edge the camera keeps the player, as they face right and as they face left.</summary>
    private (int Right, int Left) _places;

    /// <summary>How many pixels below the view's top the camera keeps the player, as they rise and at any other time.</summary>
    private (int Rising, int Otherwise) _above;

    /// <summary>Where the player stood when it was last brought up to date, for what is said when it is found wrong.</summary>
    private PixelPosition _player;

    /// <summary>Whether the reach has been found wrong for the room, and allows everything.</summary>
    private bool _wrong;

    /// <summary>
    /// The cell the reach was last found from, none before the first; the terrain's tile changes then
    /// (<see cref="Terrain.TileChanges"/>); and whether each of its blocks could be passed then, in its order.
    /// </summary>
    private int _start = -1;

    /// <summary>How often the terrain's tiles had changed when the reach was last found (<see cref="Terrain.TileChanges"/>).</summary>
    private int _tileChanges;

    /// <summary>Whether a body could pass each of the terrain's blocks when last asked, in the terrain's order of them.</summary>
    private bool[] _blocksPassable = [];

    /// <summary>A reach over <paramref name="terrain"/>, the terrain of the room named <paramref name="room"/>.</summary>
    /// <param name="terrain">What the player's way is found through, its layout loaded.</param>
    /// <param name="room">What the room is called where the reach is said to be wrong for it.</param>
    public ViewReach(Terrain terrain, string room)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        (_terrain, _room) = (terrain, room);
    }

    /// <summary>
    /// Finds where the player at <paramref name="player"/> can now get, the camera keeping them at
    /// <paramref name="placeFacingRight"/> or <paramref name="placeFacingLeft"/> across its view and
    /// <paramref name="aboveRising"/> or <paramref name="aboveOtherwise"/> below its top.
    /// </summary>
    /// <param name="player">Where the player stands; past the room's edges, the nearest tile of it is begun from.</param>
    /// <param name="placeFacingRight">How many pixels from the view's left edge they are kept while they face right.</param>
    /// <param name="placeFacingLeft">How many pixels from the view's left edge they are kept while they face left.</param>
    /// <param name="aboveRising">How many pixels below the view's top they are kept while they rise.</param>
    /// <param name="aboveOtherwise">How many pixels below the view's top they are kept at any other time.</param>
    public void Update(PixelPosition player, int placeFacingRight, int placeFacingLeft, int aboveRising, int aboveOtherwise)
    {
        (_player, _places, _above) = (player, (placeFacingRight, placeFacingLeft), (aboveRising, aboveOtherwise));
        if (_wrong)
            return;
        _size = _terrain.TileSize;
        (_columns, _rows) = (_terrain.WidthInPixels / _size, _terrain.HeightInPixels / _size);
        int startColumn = Math.Clamp(player.X.Whole / _size, 0, _columns - 1), startRow = Math.Clamp(player.Y.Whole / _size, 0, _rows - 1);
        if (StillReaches(startRow * _columns + startColumn))
            return;
        if (_reached.Length != _columns * _rows || _rowSpans.Length != _rows)
            (_reached, _rowSpans, _columnSpans) = (new bool[_columns * _rows], new (int, int)[_rows], new (int, int)[_columns]);
        Array.Clear(_reached);
        Array.Fill(_rowSpans, (int.MaxValue, int.MinValue));
        Array.Fill(_columnSpans, (int.MaxValue, int.MinValue));
        _start = startRow * _columns + startColumn;
        Reach(startColumn, startRow);
        while (_waiting.Count > 0)
        {
            int cell = _waiting.Dequeue();
            int column = cell % _columns, row = cell / _columns;
            if (column > 0 && _terrain.IsPassable(column - 1, row))
                Reach(column - 1, row);
            if (column < _columns - 1 && _terrain.IsPassable(column + 1, row))
                Reach(column + 1, row);
            if (row > 0 && _terrain.IsPassable(column, row - 1))
                Reach(column, row - 1);
            if (row < _rows - 1 && _terrain.IsPassable(column, row + 1))
                Reach(column, row + 1);
        }
    }

    /// <summary>
    /// How far across the camera could show, at the height of a camera's view at <paramref name="view"/>, from where
    /// the player can get: from one pixel to just short of another. Null where the reach has been found wrong.
    /// </summary>
    /// <param name="view">The camera's view, in the room's pixels, of which only its height and width and its place down count.</param>
    public (int Start, int End)? Across(PixelRect view) => Along(view, across: true);

    /// <summary>The same, down, at where across the camera's view is.</summary>
    /// <param name="view">The camera's view, in the room's pixels, of which only its height and width and its place across count.</param>
    public (int Start, int End)? Down(PixelRect view) => Along(view, across: false);

    /// <summary>
    /// How far one way the camera could show from the tiles the player can get to whose camera's view would meet
    /// <paramref name="view"/> the other way: from each, the camera keeps the player at its place in the view.
    /// </summary>
    /// <param name="view">The camera's view, in the room's pixels.</param>
    /// <param name="across">Whether the way asked about is across, not down.</param>
    /// <returns>The first pixel and the one just past the last; null where the reach is wrong, or no tile's view would meet this one.</returns>
    private (int Start, int End)? Along(PixelRect view, bool across)
    {
        if (_wrong)
            return null;
        (int Most, int Least) acrossPlaces = (Math.Max(_places.Right, _places.Left), Math.Min(_places.Right, _places.Left));
        (int Most, int Least) downPlaces = (Math.Max(_above.Rising, _above.Otherwise), Math.Min(_above.Rising, _above.Otherwise));
        // A camera showing the player in a tile has its corner this far before them to this far, each way. Whether it
        // meets the view the other way is the tile's row's (across) or column's (down) alone, and how far it shows this
        // way grows with the tile: so each row or column that meets gives its first tile's start and its last's end.
        (int Most, int Least) otherPlaces = across ? downPlaces : acrossPlaces;
        (int Most, int Least) places = across ? acrossPlaces : downPlaces;
        (int otherLength, int otherStart, int length) = across ? (view.Height, view.Top, view.Width) : (view.Width, view.Left, view.Height);
        (int First, int Last)[] spans = across ? _rowSpans : _columnSpans;
        int start = int.MaxValue, end = int.MinValue;
        for (int line = 0; line < spans.Length; line++)
        {
            (int first, int last) = spans[line];
            if (first > last)
                continue;
            (int from, int to) = Shows(line, otherPlaces, otherLength);
            if (from >= otherStart + otherLength || to <= otherStart)
                continue;
            (start, end) = (Math.Min(start, Shows(first, places, length).From), Math.Max(end, Shows(last, places, length).To));
        }

        return start <= end ? (start, end) : null;
    }

    /// <summary>What a camera showing the player in the tile at <paramref name="tile"/> one way could show that way.</summary>
    /// <param name="tile">The tile's column, or its row where the way is down.</param>
    /// <param name="places">The furthest and the nearest the camera keeps the player from its view's start, in pixels.</param>
    /// <param name="length">How many pixels the camera's view spans that way.</param>
    private (int From, int To) Shows(int tile, (int Most, int Least) places, int length) =>
        (tile * _size - places.Most, (tile + 1) * _size - places.Least + length);

    /// <summary>
    /// Checks the camera's view at <paramref name="view"/> against the reach: one that shows more of the room than the
    /// reach allows means the reach is wrong for the room, which is said in full, and the reach allows everything until the room is left.
    /// </summary>
    /// <param name="view">The camera's view, in the room's pixels; what of it lies past the room's edges is passed over.</param>
    public void Check(PixelRect view)
    {
        // Only what the camera shows of the room itself can be past the reach: past the room's edges is no part of it.
        int left = Math.Max(view.Left, 0), right = Math.Min(view.Right, _terrain.WidthInPixels);
        int top = Math.Max(view.Top, 0), bottom = Math.Min(view.Bottom, _terrain.HeightInPixels);
        if (Across(view) is not { } across || Down(view) is not { } down
            || (left >= across.Start && right <= across.End && top >= down.Start && bottom <= down.End))
            return;
        _wrong = true;
        GD.PrintErr(
            $"[widescreen reach] In the room \"{_room}\" the camera shows {view.Left} to {view.Right} across and {view.Top} to " +
            $"{view.Bottom} down, past the reach {across.Start} to {across.End} across and {down.Start} to {down.End} down, " +
            $"with the player at ({_player.X.Whole}, {_player.Y.Whole}). The display no longer keeps to the reach in this " +
            "room until it is left.");
    }

    /// <summary>
    /// Whether the reach last found is the reach from the cell <paramref name="start"/>, keeping what it was found from up
    /// to date: no tile and no block's passing changed since, and <paramref name="start"/> the cell it was found from or,
    /// where that one could be passed, one reached from it, which reaches all it reaches. Found afresh every update, it
    /// read every tile the player could get to, an eighth of an update's work (#4439).
    /// </summary>
    /// <param name="start">The cell the player is in now, by its place row by row.</param>
    private bool StillReaches(int start)
    {
        IReadOnlyList<Block> blocks = _terrain.Blocks;
        bool same = _start >= 0 && _terrain.TileChanges == _tileChanges && _blocksPassable.Length == blocks.Count;
        if (_blocksPassable.Length != blocks.Count)
            _blocksPassable = new bool[blocks.Count];
        for (int block = 0; block < blocks.Count; block++)
        {
            bool passable = Terrain.IsPassable(blocks[block]);
            same &= _blocksPassable[block] == passable;
            _blocksPassable[block] = passable;
        }

        _tileChanges = _terrain.TileChanges;
        return same && (start == _start || (_reached[start] && _terrain.IsPassable(_start % _columns, _start / _columns)));
    }

    /// <summary>Takes a tile as one the player can get to, its neighbours to be looked at in their turn; one already reached is passed over.</summary>
    /// <param name="column">The tile's column, which its row's span is widened to.</param>
    /// <param name="row">The tile's row, which its column's span is widened to.</param>
    private void Reach(int column, int row)
    {
        int cell = row * _columns + column;
        if (_reached[cell])
            return;
        _reached[cell] = true;
        _waiting.Enqueue(cell);
        _rowSpans[row] = (Math.Min(_rowSpans[row].First, column), Math.Max(_rowSpans[row].Last, column));
        _columnSpans[column] = (Math.Min(_columnSpans[column].First, row), Math.Max(_columnSpans[column].Last, row));
    }
}
