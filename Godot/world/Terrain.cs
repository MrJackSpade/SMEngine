using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// A room's tile grid. It owns every tile's collision, the state of every block, and the drawing of its tiles. The
/// layout is an asset the room names; a room scene never stores its tiles. Terrain does not know the player, enemies
/// or weapons: it is told a rectangle touched it or a hit landed on it, and answers from its tiles' and blocks' rules.
/// </summary>
[Tool]
public partial class Terrain : Node2D, ITerrainShape, Ui.IRecoloured
{
    /// <summary>The colours of its tiles' pictures shown as others, made the first time any is asked for.</summary>
    private Ui.Recolouring? _recolouring;

    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<ColourSwap> swaps) => (_recolouring ??= new Ui.Recolouring(this)).Recolour(source, swaps);

    /// <inheritdoc/>
    public bool ShowsPicturesIn(string place)
    {
        if (_content is not { } content)
            return false;
        if (!_showsPicturesIn.TryGetValue(place, out bool shows))
        {
            shows = _tiles.Any(row => row.Any(tile => tile.Picture.Length > 0 && Ui.Recolouring.LiesIn(content.Named(tile.Picture), place)));
            _showsPicturesIn[place] = shows;
        }

        return shows;
    }

    /// <summary>Whether the tiles in place show a picture from each place asked about since they last changed.</summary>
    private readonly Dictionary<string, bool> _showsPicturesIn = new(StringComparer.Ordinal);

    /// <summary>The layout's data file, as a path within the assets tree.</summary>
    [Export(PropertyHint.File)]
    public string LayoutFile { get; set; } = "";

    /// <summary>
    /// How far the terrain is shown from where it is, in pixels: a wall that rattles is shown shifted while it does.
    /// It changes nothing about where the terrain is.
    /// </summary>
    public Vector2I ShownShift
    {
        get => new((int)Position.X - _thrown.X, (int)Position.Y - _thrown.Y);
        set => Position = value + _thrown;
    }

    /// <summary>How far a shake throws it now, which is in its node's place and taken out of <see cref="ShownShift"/>.</summary>
    private Vector2I _thrown;

    /// <summary>
    /// How far a shake of the room throws the terrain this update, beyond where it is shown at rest
    /// (<see cref="ShownShift"/>, which it leaves as it is). The room says, each time it shows itself.
    /// </summary>
    internal Vector2I Thrown
    {
        get => _thrown;
        set
        {
            Vector2I rest = ShownShift;
            _thrown = value;
            Position = rest + value;
        }
    }

    /// <summary>The loaded layout.</summary>
    private TerrainLayout? _layout;

    /// <summary>How many updates the terrain has been stepped, and the row and column of each of its tiles that steps through pictures.</summary>
    private long _updates;

    /// <summary>The row and column of each tile in place that steps through pictures, found again as the tiles change.</summary>
    private (int Row, int Column)[] _movingTiles = [];

    /// <summary>The tiles in place right now, by row then column: the layout's, with any patches applied.</summary>
    private TileDefinition[][] _tiles = [];

    /// <summary>The block covering each tile, by row then column; null where there is none.</summary>
    private Block?[][] _blockAt = [];

    /// <summary>The sounds of the blocks that have broken and not yet been asked for: one for each block, with it, in the order they broke.</summary>
    private readonly List<(string Sound, Block From)> _breakSounds = [];

    /// <summary>The facts of the blocks that have broken and not yet been asked for (<see cref="TakeBrokenFacts"/>), in the order they are to be recorded.</summary>
    private readonly List<string> _brokenFacts = [];

    /// <summary>Every block, in reading order of its top-left tile.</summary>
    private readonly List<Block> _blocks = [];

    /// <summary>
    /// The reactions hits on tiles' second blocks have set off (<see cref="TakeHitOnSecondBlock"/>), each a block of
    /// its own that lives out its reaction holding a room object place, and is gone as it ends.
    /// </summary>
    private readonly List<Block> _secondBlockReactions = [];

    /// <summary>The block types loaded so far, by data file.</summary>
    private readonly Dictionary<string, BlockType> _blockTypes = new(StringComparer.Ordinal);

    /// <summary>The tiles each applied patch replaced, by patch name, for taking it back.</summary>
    private readonly Dictionary<string, TileDefinition[][]> _replacedBy = new(StringComparer.Ordinal);

    /// <summary>
    /// The cells, by row and column, where an applied patch has raised an unseen wall (<see cref="IsUnseenWall"/>): a
    /// solid tile laid over an open one, drawn as the open still, showing what the open tile showed or a picture of the
    /// open's (<see cref="DrawnAsRock"/>).
    /// </summary>
    private readonly HashSet<(int Row, int Column)> _openMadeSolid = [];

    /// <summary>Where the layout came from, for loading block types and pictures.</summary>
    private ContentLibrary? _content;

    /// <summary>The pictures its tiles show, packed together so that its passes over them draw in a few draw calls; made as its layout loads.</summary>
    private TileAtlas? _atlas;

    /// <summary>
    /// What each tile showed when its pieces were last drawn: its picture, whether it lay in the wall's layer, and whether
    /// it cast a shadow, by row and column; how a change finds the pieces it touches (<see cref="ChangedPieces"/>).
    /// </summary>
    private string[][] _drawnPicture = [];

    /// <summary>Whether each tile lay in the wall's layer when its pieces were last drawn, by row then column.</summary>
    private bool[][] _drawnInWall = [];

    /// <summary>Whether each tile cast a shadow when its pieces were last drawn, by row then column.</summary>
    private bool[][] _drawnCasting = [];

    /// <summary>
    /// Raised when what some tiles show has changed, with the pieces they lie in (<see cref="TileChunks"/>, by row and
    /// column of pieces), or null when every piece is to be drawn again.
    /// </summary>
    internal event Action<IReadOnlyCollection<Vector2I>?>? PiecesChanged;

    /// <summary>Whether it has a layout loaded, and so tiles to draw.</summary>
    internal bool HasLayout => _layout is not null;

    /// <summary>The loaded layout.</summary>
    /// <exception cref="InvalidOperationException">No layout has been loaded.</exception>
    private TerrainLayout Layout => _layout ?? throw new InvalidOperationException("The terrain has no layout loaded.");

    /// <summary>The name of the set of graphics the layout is drawn with; empty when the layout names none.</summary>
    public string Graphics => Layout.Graphics;

    /// <summary>The width and height of a tile, in pixels.</summary>
    public int TileSize => Layout.TileSize;

    /// <summary>The room's width, in pixels.</summary>
    public int WidthInPixels => Layout.Columns * Layout.TileSize;

    /// <summary>The room's height, in pixels.</summary>
    public int HeightInPixels => Layout.Rows * Layout.TileSize;

    /// <summary>Every block, in reading order.</summary>
    public IReadOnlyList<Block> Blocks => _blocks;

    /// <summary>
    /// The parts of loading it as <see cref="Load"/> does, each to be done in turn, for a room made ready ahead of its
    /// entering (#4938): its shadows built whole on a worker thread, and its light on its tiles following them once it
    /// is settled (<see cref="Settle"/>).
    /// </summary>
    /// <remarks>
    /// Its parts, each one step of the preparation of a room made ready ahead, which takes one an update (#5187): the
    /// layout read and its pictures packed, the layers made and the pieces showing something new found, the pieces made,
    /// and the light on the tiles followed. Done all at once, a large room's tiles held up the update a ride into it
    /// began its passage on.
    /// </remarks>
    /// <param name="content">The files, with any mods laid over them, that the layout, its blocks and its pictures are read from.</param>
    public IEnumerable<Action> LoadAhead(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _lightsLater = true;
        return LoadInParts(content);
    }

    /// <summary>
    /// Settles a terrain loaded ahead (<see cref="LoadAhead"/>), as its room is entered: its shadows finished, and its
    /// light on its tiles following them. A terrain loaded otherwise is settled already.
    /// </summary>
    public void Settle()
    {
        if (!_lightsLater)
            return;
        _lightsLater = false;
        if (_shadows is null)
            return;
        _shadows.Finish();
        LightFollowsShadows();
    }

    /// <summary>Whether its shadows are built whole on a worker thread, as it was loaded ahead (<see cref="LoadAhead"/>), until it is settled.</summary>
    private bool _lightsLater;

    /// <summary>Loads the layout this terrain names and puts every tile and block in its starting state.</summary>
    /// <param name="content">The files, with any mods laid over them, that the layout, its blocks and its pictures are read from.</param>
    public void Load(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        foreach (Action part in LoadInParts(content))
            part();
    }

    /// <summary>The parts of loading the layout this terrain names, each done in turn (<see cref="Load"/>, <see cref="LoadAhead"/>).</summary>
    /// <param name="content">The files the first part reads the layout from, and keeps for its blocks and pictures.</param>
    private IEnumerable<Action> LoadInParts(ContentLibrary content)
    {
        yield return () => ReadLayout(content);
        foreach (Action part in ShowTilesInPlaceInParts())
            yield return part;
    }

    /// <summary>Reads the layout this terrain names and puts every tile and block in its starting state, not yet shown.</summary>
    /// <param name="content">The files the layout is read from; its pictures are read as its own set of graphics has them.</param>
    /// <exception cref="InvalidOperationException">The terrain names no layout.</exception>
    private void ReadLayout(ContentLibrary content)
    {
        if (LayoutFile.Length == 0)
            throw new InvalidOperationException($"The terrain \"{Name}\" names no layout file.");
        _layout = TerrainLayout.Read(content, LayoutFile);
        // What is rock is told by the tiles' kinds, or from how the room shows its pictures (RockToldBy).
        _byPictures = RockToldBy == RockTold.ByPictures
            ? new RockByPictures(
                OutsideBlocks(_layout.Tiles).Concat(_layout.Patches.Values.SelectMany(patch => OutsideBlocks(patch.Tiles))),
                _layout.TileSize, TileColours, NotRockWhenOpen)
            : null;
        _solidPictures = [.. SolidPictures(_layout.Tiles).Concat(_layout.Patches.Values.SelectMany(patch => SolidPictures(patch.Tiles)))];

        // A block type shared by every set of graphics names its pictures with the set left out: the layout's is put in.
        _content = content.DrawnWith(_layout.Graphics);
        _atlas = new TileAtlas(_content, _layout.TileSize);
        _drawnPicture = [];
        _rockPixels.Clear();
        _slopeShapes.Clear();
        _openToTheRoom.Clear();
        ShowCells();
        _updates = 0;
        _tiles = _layout.Tiles.Select(row => row.ToArray()).ToArray();
        _replacedBy.Clear();
        _openMadeSolid.Clear();
        _blocks.Clear();
        _secondBlockReactions.Clear();
    }

    /// <summary>
    /// The tiles of <paramref name="tiles"/>, rows of them, that no block covers past its first: a block's other tiles
    /// are written as open tiles showing its pictures, and they are the block's, neither the open's nor the rock's.
    /// Counted as open, pillars that are blocks two tiles square made their pictures the open's, and the
    /// solid tiles at the pillars' feet showing the same pictures were lit as the open air over the acid (#4580).
    /// </summary>
    /// <param name="tiles">The tiles of the layout, or of one of its patches, by row then column.</param>
    private static IEnumerable<TileDefinition> OutsideBlocks(TileDefinition[][] tiles)
    {
        HashSet<(int Row, int Column)> covered = BlockParts(tiles);
        for (int row = 0; row < tiles.Length; row++)
        {
            for (int column = 0; column < tiles[row].Length; column++)
            {
                if (!covered.Contains((row, column)))
                    yield return tiles[row][column];
            }
        }
    }

    /// <summary>The places (rows and columns) in <paramref name="tiles"/> of the tiles a block covers past its first, which the layout writes as open tiles showing its pictures.</summary>
    /// <param name="tiles">The tiles of the layout, or of one of its patches, by row then column.</param>
    private static HashSet<(int Row, int Column)> BlockParts(TileDefinition[][] tiles)
    {
        var covered = new HashSet<(int Row, int Column)>();
        for (int row = 0; row < tiles.Length; row++)
        {
            for (int column = 0; column < tiles[row].Length; column++)
            {
                TileDefinition tile = tiles[row][column];
                if (tile.Kind != TileKind.Block)
                    continue;
                for (int y = 0; y < tile.BlockHeight; y++)
                {
                    for (int x = 0; x < tile.BlockWidth; x++)
                    {
                        if (x > 0 || y > 0)
                            covered.Add((row + y, column + x));
                    }
                }
            }
        }

        return covered;
    }

    /// <summary>
    /// The pictures <paramref name="tiles"/>, rows of them, show on something solid: a solid tile, a slope, or any tile of
    /// a block, each frame of one that steps through pictures (<see cref="PictureSeenAt"/>).
    /// </summary>
    /// <param name="tiles">The tiles of the layout, or of one of its patches, by row then column.</param>
    /// <returns>The pictures' paths; one shown on several tiles is given for each.</returns>
    private static IEnumerable<string> SolidPictures(TileDefinition[][] tiles)
    {
        HashSet<(int Row, int Column)> parts = BlockParts(tiles);
        for (int row = 0; row < tiles.Length; row++)
        {
            for (int column = 0; column < tiles[row].Length; column++)
            {
                TileDefinition tile = tiles[row][column];
                if (tile.Kind is not (TileKind.Solid or TileKind.Slope or TileKind.Block) && !parts.Contains((row, column)))
                    continue;
                if (tile.Picture.Length > 0)
                    yield return tile.Picture;
                foreach (string frame in tile.Frames)
                    yield return frame;
            }
        }
    }

    /// <summary>
    /// Takes up the tiles in place after they changed, by the layout loading or a patch coming or going: their
    /// blocks, whether any of them steps through pictures, and where their pictures come from.
    /// </summary>
    private void ShowTilesInPlace()
    {
        foreach (Action part in ShowTilesInPlaceInParts())
            part();
    }

    /// <summary>The parts of <see cref="ShowTilesInPlace"/>, each done in turn: its blocks built and its pictures packed, then each part of its drawing.</summary>
    private IEnumerable<Action> ShowTilesInPlaceInParts()
    {
        yield return () =>
        {
            TileChanges++;
            _continuedBy = null;
            _movingTiles = [.. AllTiles().Where(at => _tiles[at.Row][at.Column].Frames.Count > 0)];
            _showsPicturesIn.Clear();
            RebuildBlocks();
            PackPictures();
            _changedSinceShown.Clear();
        };
        foreach (Action part in RedrawInParts(null))
            yield return part;
    }

    /// <summary>
    /// Packs into its atlas every picture its tiles can show as they are and as its patches would have them: each
    /// tile's picture, every frame of one that steps through pictures, and the one it shows when seen through, and the
    /// part of each drawn in front; and what its blocks show now. A picture a block shows later is packed as it is first
    /// shown.
    /// </summary>
    private void PackPictures()
    {
        if (_atlas is null || _content is null)
            return;
        var pictures = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<TileDefinition> tiles = _tiles.SelectMany(row => row)
            .Concat(Layout.Patches.Values.SelectMany(patch => patch.Tiles.SelectMany(row => row)));
        foreach (TileDefinition tile in tiles)
        {
            pictures.Add(tile.Picture);
            pictures.UnionWith(tile.Frames);
            if (tile.SeenPicture is { } seen)
                pictures.Add(seen);
        }

        for (int row = 0; row < _tiles.Length; row++)
        {
            for (int column = 0; column < _tiles[row].Length; column++)
                pictures.Add(PictureShownAt(row, column));
        }

        pictures.Remove("");
        var fronts = pictures.Select(_content.FrontOf).OfType<string>().ToList();
        _atlas.Pack(pictures.Concat(fronts));
    }

    /// <summary>
    /// Whether the tile at a point of the room draws a picture now: scenery, as against open space. A block broken
    /// away shows none where it lay. A point outside the room's
    /// tiles has none.
    /// </summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    public bool ShowsTileAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return false;
        return PictureShownAt(y / TileSize, x / TileSize).Length > 0;
    }

    /// <summary>
    /// What the tile at a row and column shows to an ability that reveals by sight (#4404), drawn where its sight falls
    /// over the tiles as they are shown (<see cref="DrawSeen"/>): a hidden block's own picture (<see cref="Block.PictureSeen"/>),
    /// or the picture a tile names for it, empty where it is seen as nothing; null for a tile sight sees as it is
    /// shown. A tile the scope sees as nothing that is no block either, only a picture of the room's background (a face
    /// in the wall, say), keeps its picture: seen as nothing, it left the room's black behind it, and the room's
    /// background was gone wherever the scope looked (the owner's, 2026-12-01). A picture the room shows on something
    /// solid (<see cref="SolidPictures"/>) is no background: an open tile showing it is a false wall, blocks the player
    /// rolls through, and the scope shows it as nothing (the owner's, 2026-12-05, #4514).
    /// </summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    internal string? PictureSeenAt(int row, int column)
    {
        TileDefinition tile = _tiles[row][column];
        if (_blockAt[row][column] is { } block)
        {
            int size = TileSize;
            int part = (row - block.Rect.Top / size) * (block.Rect.Width / size) + column - block.Rect.Left / size;
            if (block.PictureSeen(tile.PictureAt(_updates), part) is { } own)
                return own;
        }

        if (tile.SeenPicture is null || (tile.SeenPicture.Length == 0 && tile.Kind == TileKind.Empty && !_solidPictures.Contains(tile.Picture)))
            return null;
        return tile.SeenPicture;
    }

    /// <summary>
    /// Draws on <paramref name="on"/>, laid as the tiles are, what sight sees of the tiles in <paramref name="tiles"/>
    /// (rows and columns) that it sees otherwise than they are shown (<see cref="PictureSeenAt"/>): each one's picture
    /// as sight sees it, or the room's black where it is seen as nothing. What draws it clips it to where the sight falls.
    /// </summary>
    /// <param name="on">What is drawing itself, whose first pixel lies at the room's.</param>
    /// <param name="tiles">The tiles the sight may fall on: the first column and row, and how many of each; what lies outside the room is passed over.</param>
    internal void DrawSeen(CanvasItem on, Rect2I tiles)
    {
        if (_layout is null || _atlas is null)
            return;
        int size = TileSize;
        for (int row = Math.Max(0, tiles.Position.Y); row < Math.Min(tiles.End.Y, _tiles.Length); row++)
        {
            for (int column = Math.Max(0, tiles.Position.X); column < Math.Min(tiles.End.X, _tiles[row].Length); column++)
            {
                if (PictureSeenAt(row, column) is not { } picture)
                    continue;
                var at = new Rect2(column * size, row * size, size, size);
                if (picture.Length == 0)
                {
                    on.DrawRect(at, Colors.Black);
                    continue;
                }

                (Texture2D page, Rect2 region) = _atlas.Get(picture);
                on.DrawTextureRectRegion(page, at, region);
            }
        }
    }

    /// <summary>
    /// Moves the terrain's moving tiles on by one update.
    /// </summary>
    public void StepAnimations()
    {
        _updates++;
        // Only the moving tiles whose picture turns on this update are drawn and lit again: a long hall, 192 tiles
        // across, worked out every tile it has on every update while its spikes moved, which turn every 8th (#4577).
        _changedSinceShown.UnionWith(_movingTiles.Where(at => _tiles[at.Row][at.Column].PictureAt(_updates) != _tiles[at.Row][at.Column].PictureAt(_updates - 1)));
    }

    /// <summary>
    /// Moves every block's timers on by one update: blocks being stood on give way, and broken ones regrow when their
    /// time is up, whatever stands in their space.
    /// </summary>
    public void StepChanges()
    {
        foreach (Block block in _blocks)
        {
            bool stood = !block.Broken, reacted = block.IsReacting;
            if (block.Step())
                _changedSinceShown.UnionWith(TilesOf(block.Rect));
            if (stood && block.Broken)
                NoteBroken(block, by: null);
            if (block.HasShownItsBreaking && block.Type.Records.Length > 0)
                _brokenFacts.Add(block.Type.Records);

            // A block whose reaction was over as this update began gives its room object's place back: the room object
            // leaves on the update after the one it set the block back on.
            if (!reacted)
                Places.Free(block);
        }

        // A reaction a hit on a tile's second block set off lives out its time, and is gone with its place as it ends.
        foreach (Block reaction in _secondBlockReactions.ToList())
        {
            if (reaction.IsReacting)
            {
                if (reaction.Step())
                    _changedSinceShown.UnionWith(TilesOf(reaction.Rect));
                continue;
            }

            Places.Free(reaction);
            _secondBlockReactions.Remove(reaction);
            _changedSinceShown.UnionWith(TilesOf(reaction.Rect));
        }
    }

    /// <summary>
    /// The tiles whose picture, kind or block has changed since the terrain was last shown (<see cref="ShowChanges"/>):
    /// a moving tile turned, a block broken, revealed, giving way or grown back.
    /// </summary>
    private readonly HashSet<(int Row, int Column)> _changedSinceShown = [];

    /// <summary>
    /// Draws again, and lights again, the tiles that changed since it was last shown, all at once: asked once an update,
    /// as the room shows everything where it stands. A great blast breaking a room's blocks one hit after another drew
    /// and lit the whole room again for each, up to seven times an update in a large room (#4582).
    /// </summary>
    internal void ShowChanges()
    {
        if (_changedSinceShown.Count == 0)
            return;
        List<(int Row, int Column)> changed = [.. _changedSinceShown];
        _changedSinceShown.Clear();
        Redraw(changed);
    }

    /// <summary>The tiles a rectangle of the room's pixels lies on.</summary>
    /// <param name="rect">The rectangle, any part of which may lie outside the room.</param>
    /// <returns>The row and column of each, those within the room alone.</returns>
    private IEnumerable<(int Row, int Column)> TilesOf(PixelRect rect)
    {
        int size = TileSize;
        for (int row = Math.Max(0, rect.Top / size); row <= Math.Min(Rows - 1, (rect.Bottom - 1) / size); row++)
        {
            for (int column = Math.Max(0, rect.Left / size); column <= Math.Min(Columns - 1, (rect.Right - 1) / size); column++)
                yield return (row, column);
        }
    }

    /// <summary>The sounds of the blocks that broke since this was last asked: one for each block, with it, in the order they broke.</summary>
    public IReadOnlyList<(string Sound, Block From)> TakeBreakSounds()
    {
        (string Sound, Block From)[] sounds = [.. _breakSounds];
        _breakSounds.Clear();
        return sounds;
    }

    /// <summary>Whether any picture was last drawn on the tile at the pixel <paramref name="x"/>, <paramref name="y"/>; false outside the room.</summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal bool HasPictureDrawnAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return false;
        if (_drawnPicture.Length != _tiles.Length)
            throw new InvalidOperationException("The terrain has not been drawn, and shows no pictures yet.");
        return _drawnPicture[y / TileSize][x / TileSize].Length > 0;
    }

    /// <summary>The picture last drawn on the tile at the pixel <paramref name="x"/>, <paramref name="y"/>, by its path in the room's set of graphics; none outside the room or where no picture is drawn.</summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    /// <returns>The path; empty for none.</returns>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal string PictureDrawnAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return "";
        if (_drawnPicture.Length != _tiles.Length)
            throw new InvalidOperationException("The terrain has not been drawn, and shows no pictures yet.");
        string picture = _drawnPicture[y / TileSize][x / TileSize];
        if (picture.Length == 0)
            return "";
        ContentLibrary content = _content ?? throw new InvalidOperationException("The terrain has no content to read its tiles' pictures from.");
        return content.Named(picture);
    }

    /// <summary>
    /// The pages the tiles' pictures are drawn from, as their atlas has them (<see cref="TileAtlas.Pages"/>), and how many of the
    /// game's pixels each picture's cell on them is across, its border included, and its border; for a look's shader that reads
    /// the tiles as they are drawn (<see cref="Looks.LookTiles"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal (IEnumerable<(Texture2D Picture, int Size)> Pages, int Cell, int Inset) Atlas =>
        _atlas is { } atlas ? (atlas.Pages, atlas.Cell, TileAtlas.Inset) : throw new InvalidOperationException("The terrain has not been drawn, and has no pictures packed.");

    /// <summary>
    /// Where the picture last drawn on the tile at <paramref name="row"/> and <paramref name="column"/> lies among the pages of
    /// <see cref="Atlas"/>, or the part of it drawn in front of the room's things where <paramref name="front"/>: the number of
    /// its page and its cell there; none where no picture is drawn, or where it has no part in front.
    /// </summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    /// <param name="front">Whether it is the part drawn in front that is asked for, not the whole picture.</param>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal (int Page, Vector2I Cell)? AtlasPlaceAt(int row, int column, bool front)
    {
        if (_drawnPicture.Length != _tiles.Length || _atlas is null || _content is null)
            throw new InvalidOperationException("The terrain has not been drawn, and shows no pictures yet.");
        string picture = _drawnPicture[row][column];
        if (picture.Length == 0)
            return null;
        if (!front)
            return _atlas.PlaceOf(picture);
        return _content.FrontOf(picture) is { } part ? _atlas.PlaceOf(part) : null;
    }

    /// <summary>
    /// The colours of the picture last drawn on the tile at the pixel <paramref name="x"/>, <paramref name="y"/>, the most used
    /// first (<see cref="ContentLibrary.Palette"/>), worked out once for each picture; none outside the room or where no
    /// picture is drawn.
    /// </summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal IReadOnlyList<Color> ColoursShownAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return [];
        if (_drawnPicture.Length != _tiles.Length)
            throw new InvalidOperationException("The terrain has not been drawn, and shows no colours yet.");
        ContentLibrary content = _content ?? throw new InvalidOperationException("The terrain has no content to read its tiles' pictures from.");
        string picture = _drawnPicture[y / TileSize][x / TileSize];
        return picture.Length == 0 ? [] : content.Palette(picture);
    }

    /// <summary>
    /// The colour of the pixel <paramref name="x"/>, <paramref name="y"/> of the picture last drawn on its tile, as the tiles'
    /// pictures are kept (<see cref="TileColours"/>), never read from the graphics card; none outside the room, where no picture
    /// is drawn, or where its pixel is less than half drawn.
    /// </summary>
    /// <param name="x">How many of the room's pixels from its left edge.</param>
    /// <param name="y">How many of the room's pixels from its top.</param>
    /// <exception cref="InvalidOperationException">The terrain has not been drawn.</exception>
    internal Color? ColourShownAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= WidthInPixels || y >= HeightInPixels)
            return null;
        if (_drawnPicture.Length != _tiles.Length)
            throw new InvalidOperationException("The terrain has not been drawn, and shows no colours yet.");
        int size = TileSize;
        string picture = _drawnPicture[y / size][x / size];
        if (picture.Length == 0)
            return null;
        byte[] colours = TileColours(picture);
        int at = ((y % size) * size + x % size) * 4;
        return colours[at + 3] < DrawnAlpha ? null : Color.Color8(colours[at], colours[at + 1], colours[at + 2]);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        // In the editor a room scene shows its real terrain through the same path the game uses.
#if TOOLS
        if (Godot.Engine.IsEditorHint() && LayoutFile.Length > 0 && _layout is null)
            Load(ContentLibrary.ForEditor);
#endif
    }

    /// <summary>
    /// Its layers of tiles, from the back (<see cref="TerrainLayer"/>): the mid-ground, the wall tiles, and the
    /// foreground. The terrain draws nothing itself: each layer draws its own tiles at its own depth.
    /// </summary>
    private TerrainLayer? _midGround, _wall, _foreground;

    /// <summary>Makes its layers of tiles, once: in the editor too, as they are the room's picture.</summary>
    private void MakeLayers()
    {
        if (_wall is not null)
            return;
        _midGround = new TerrainLayer { Name = "MidGround", Is = TerrainLayer.Kind.MidGround, ZAsRelative = false, ZIndex = RoomDepth.MidGround, UseParentMaterial = true };
        _wall = new TerrainLayer { Name = "Wall", Is = TerrainLayer.Kind.Wall, UseParentMaterial = true };
        _foreground = new TerrainLayer { Name = "Foreground", Is = TerrainLayer.Kind.Foreground, ZAsRelative = false, ZIndex = RoomDepth.TilesInFront, UseParentMaterial = true };
        foreach (TerrainLayer layer in (TerrainLayer[])[_midGround, _wall, _foreground])
        {
            AddChild(layer, forceReadableName: false, InternalMode.Back);
            TerrainLayer.Kind kind = layer.Is;
            TileChunks.DrawFor(this, layer, (on, tiles) => DrawLayer(on, kind, tiles));
        }
    }

    /// <summary>The layer of tiles the tile at a row and column is drawn in, behind the room's things: the wall's or the mid-ground's.</summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    private TerrainLayer.Kind LayerOf(int row, int column) =>
        _blockAt[row][column] is not null || _tiles[row][column].Kind != TileKind.Empty ? TerrainLayer.Kind.Wall : TerrainLayer.Kind.MidGround;

    /// <summary>Draws one of its layers of the tiles in <paramref name="tiles"/> (rows and columns) on <paramref name="on"/>, as they are now.</summary>
    /// <param name="on">The piece of the layer drawing itself, whose first pixel lies at the room's.</param>
    /// <param name="layer">Which layer: the foreground draws its tiles' parts in front, the others the tiles that lie in them.</param>
    /// <param name="tiles">The tiles of the piece: the first column and row, and how many of each.</param>
    private void DrawLayer(CanvasItem on, TerrainLayer.Kind layer, Rect2I tiles)
    {
        if (layer == TerrainLayer.Kind.Foreground)
            DrawFront(on, FrontTiles.All, tiles);
        else
            DrawTiles(on, layer, tiles);
    }

    /// <summary>
    /// The stretches of the room open to light over a height of it (<see cref="TerrainShadows.OpenStretches"/>). Asked only of a
    /// terrain whose light meets its rock (<see cref="HasShadows"/>).
    /// </summary>
    /// <param name="top">The highest row that must be open.</param>
    /// <param name="bottom">The lowest.</param>
    /// <param name="first">The first of the columns looked at.</param>
    /// <param name="end">The column after the last of them.</param>
    /// <returns>Each stretch's first column, and the column after its last, in order.</returns>
    /// <exception cref="InvalidOperationException">The terrain is not lit.</exception>
    internal List<(int From, int To)> OpenStretches(int top, int bottom, int first, int end) =>
        (_shadows ?? throw new InvalidOperationException($"The terrain of \"{GetParent()?.Name}\" is not lit: nothing asks where light meets its rock.")).OpenStretches(top, bottom, first, end);

    /// <inheritdoc/>
    public override void _EnterTree()
    {
        MakeLayers();

        // Only play on the main canvas is lit: not the editor, nor a room a screen lays over everything.
        if (_shadows is not null || Godot.Engine.IsEditorHint() || GetCanvasLayerNode() is not null)
            return;
        _shadows = new TerrainShadows { Name = "Shadows", Of = this };
        AddChild(_shadows, forceReadableName: false, InternalMode.Back);
        // Lit, the layers take no light themselves: each has its own light, drawn at its own depth, as it is.
        foreach (TerrainLayer layer in (TerrainLayer[])[_midGround!, _wall!, _foreground!])
            layer.LightMask = 0;
        _light = new TerrainLight { Name = "Light" };
        AddChild(_light, forceReadableName: false, InternalMode.Back);
        TileChunks.DrawFor(this, _light, (on, tiles) => DrawTiles(on, TerrainLayer.Kind.Wall, tiles));
        _midLight = new TerrainLight { Name = "MidGroundLight", RoomPlace = this, ZAsRelative = false, ZIndex = RoomDepth.MidGround };
        AddChild(_midLight, forceReadableName: false, InternalMode.Back);
        TileChunks.DrawFor(this, _midLight, (on, tiles) => DrawTiles(on, TerrainLayer.Kind.MidGround, tiles));
        _air = new AirLight { Name = "Air" };
        AddChild(_air, forceReadableName: false, InternalMode.Back);
        LightFront();
        if (_layout is not null)
            FollowLight();
    }

    /// <summary>How many rows of tiles the layout has.</summary>
    internal int Rows => Layout.Rows;

    /// <summary>For each tile that open tiles continue (<see cref="TileDefinition.Continues"/>), those tiles; made when first asked after the tiles change.</summary>
    private Dictionary<Vector2I, List<Vector2I>>? _continuedBy;

    /// <summary>
    /// The places, in the room's pixels, of the open tiles that continue a tile lying within <paramref name="area"/>:
    /// such a tile is met as the block it continues, so what stands on that block reaches over it.
    /// </summary>
    /// <param name="area">A part of the room, in its pixels, as a block's rectangle.</param>
    public IEnumerable<PixelRect> ContinuingInto(PixelRect area)
    {
        if (_continuedBy is null)
        {
            _continuedBy = [];
            for (int row = 0; row < _tiles.Length; row++)
            {
                for (int column = 0; column < _tiles[row].Length; column++)
                {
                    if (_tiles[row][column].Continues is not { } way)
                        continue;
                    var into = new Vector2I(column + way.X, row + way.Y);
                    if (!_continuedBy.TryGetValue(into, out List<Vector2I>? cells))
                        _continuedBy[into] = cells = [];
                    cells.Add(new Vector2I(column, row));
                }
            }
        }

        int size = TileSize;
        for (int row = Math.Max(0, area.Top / size); row <= (area.Top + area.Height - 1) / size; row++)
        {
            for (int column = Math.Max(0, area.Left / size); column <= (area.Left + area.Width - 1) / size; column++)
            {
                if (!_continuedBy.TryGetValue(new Vector2I(column, row), out List<Vector2I>? cells))
                    continue;
                foreach (Vector2I cell in cells)
                    yield return new PixelRect(cell.X * size, cell.Y * size, size, size);
            }
        }
    }

    /// <summary>How many columns of tiles the layout has.</summary>
    internal int Columns => Layout.Columns;

    /// <summary>Each tile picture's pixels lit as rock, by the pixels of it that stop light and its sides against the open room (<see cref="OpenToTheRoom"/>).</summary>
    private readonly Dictionary<(string Picture, bool[] Blocking, ulong Open), bool[]> _openToTheRoom = [];

    /// <summary>
    /// Draws on <paramref name="on"/> the pictures, as they are now, of the tiles in <paramref name="tiles"/> (rows and
    /// columns) that lie in one layer, or of all of them for none: for a pass over its tiles drawn in pieces
    /// (<see cref="TileChunks"/>), its own or something that shows its tiles again somewhere else (<see cref="LitTiles"/>).
    /// </summary>
    /// <param name="on">What is drawing itself, whose first pixel lies at the room's.</param>
    /// <param name="layer">The one layer whose tiles are drawn; null for every tile.</param>
    /// <param name="tiles">The first column and row, and how many of each; what lies past the room's far edges is passed over.</param>
    internal void DrawTiles(CanvasItem on, TerrainLayer.Kind? layer, Rect2I tiles)
    {
        if (_layout is null || _atlas is null)
            return;
        int size = TileSize;
        for (int row = tiles.Position.Y; row < Math.Min(tiles.End.Y, _tiles.Length); row++)
        {
            for (int column = tiles.Position.X; column < Math.Min(tiles.End.X, _tiles[row].Length); column++)
            {
                if (layer is { } only && LayerOf(row, column) != only)
                    continue;
                string picture = PictureShownAt(row, column);
                if (picture.Length == 0)
                    continue;
                (Texture2D page, Rect2 region) = _atlas.Get(picture);
                on.DrawTextureRectRegion(page, new Rect2(column * size, row * size, size, size), region);
            }
        }
    }

    /// <summary>
    /// Draws on <paramref name="on"/>, at <paramref name="at"/>, the part <paramref name="part"/> (in the picture's own
    /// pixels) of a tile's picture as the terrain draws its tiles, from its atlas, in the room's set of graphics: for what
    /// lays the room's tiles again somewhere else, a hidden area's cover of them (<see cref="Objects.HiddenArea.CoverFrom"/>),
    /// which drawn from the picture by its name showed The Toilet's walls in another set's colours (#5345).
    /// </summary>
    /// <param name="on">What is drawing itself, in whose pixels <paramref name="at"/> is.</param>
    /// <param name="picture">The tile picture's path, as the room's layout names it.</param>
    /// <param name="at">Where on it the part is drawn, stretched to fill it.</param>
    /// <param name="part">What of the picture is drawn, in the picture's pixels.</param>
    /// <param name="modulate">The colour the part is multiplied by; white leaves it as it is.</param>
    /// <exception cref="InvalidOperationException">The terrain has no layout loaded.</exception>
    internal void DrawTilePicture(CanvasItem on, string picture, Rect2 at, Rect2 part, Color modulate)
    {
        if (_atlas is null)
            throw new InvalidOperationException($"The terrain of \"{GetParent()?.Name}\" has no tiles loaded to draw {picture} from.");
        (Texture2D page, Rect2 region) = _atlas.Get(picture);
        on.DrawTextureRectRegion(page, at, new Rect2(region.Position + part.Position, part.Size), modulate);
    }

    /// <summary>Which of the tiles whose picture has a part in front of the room's things a drawing of that part takes.</summary>
    internal enum FrontTiles
    {
        /// <summary>All of them.</summary>
        All,

        /// <summary>Those that cast shadows (<see cref="CastsShadow"/>): the rock.</summary>
        Rock,

        /// <summary>Those that cast none: open tiles, and solid ones drawn as the open.</summary>
        NotRock,

        /// <summary>Those with a shape of their own, solid, sloped or a block: the rock's pieces, not an open tile's.</summary>
        Shaped,
    }

    /// <summary>
    /// Draws on <paramref name="front"/> the part of the picture that lies in front of the things standing in the room,
    /// of the tiles in <paramref name="tiles"/> (rows and columns) whose picture has such a part beside it, those of them
    /// <paramref name="which"/> names.
    /// </summary>
    /// <param name="front">What is drawing itself, whose first pixel lies at the room's.</param>
    /// <param name="which">Which of the tiles that have a part in front are drawn.</param>
    /// <param name="tiles">The first column and row, and how many of each; what lies past the room's far edges is passed over.</param>
    internal void DrawFront(CanvasItem front, FrontTiles which, Rect2I tiles)
    {
        if (_layout is null || _content is null || _atlas is null)
            return;
        int size = TileSize;
        for (int row = tiles.Position.Y; row < Math.Min(tiles.End.Y, _tiles.Length); row++)
        {
            for (int column = tiles.Position.X; column < Math.Min(tiles.End.X, _tiles[row].Length); column++)
            {
                bool takes = which switch
                {
                    FrontTiles.All => true,
                    FrontTiles.Rock => CastsShadow(row, column),
                    FrontTiles.NotRock => !CastsShadow(row, column),
                    FrontTiles.Shaped => _blockAt[row][column] is not null || _tiles[row][column].Kind != TileKind.Empty,
                    _ => throw new ArgumentOutOfRangeException(nameof(which), which, "No such tiles in front."),
                };
                if (!takes)
                    continue;
                string picture = PictureShownAt(row, column);
                if (picture.Length == 0 || _content.FrontOf(picture) is not { } part)
                    continue;
                (Texture2D page, Rect2 region) = _atlas.Get(part);
                front.DrawTextureRectRegion(page, new Rect2(column * size, row * size, size, size), region);
            }
        }
    }

    /// <summary>
    /// The picture the tile at a row and column shows now; empty for one that shows nothing. Read also by what follows
    /// the tiles as they change (<see cref="TilesChanged"/>): a hot room's glow.
    /// </summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    internal string PictureShownAt(int row, int column) => PictureAt(row, column, _updates);

    /// <summary>
    /// The picture light meets the tile at a row and column as: the one it shows, but a tile whose picture turns in place
    /// is lit as its first picture, so that the rock light meets, what it covers and its outline do not turn with it. A
    /// tall shaft had a quarter of its shadows traced again on every update as its treadmills turned (#4590); a long
    /// hall's spikes, every 8th (#4577).
    /// </summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    /// <returns>The picture's path; empty for a tile that shows nothing.</returns>
    internal string PictureLitAt(int row, int column) => PictureAt(row, column, 0);

    /// <summary>The picture the tile at a row and column shows after <paramref name="updates"/> updates of its turning pictures, as its block shows it now.</summary>
    /// <param name="row">The tile's row, which must lie within the room.</param>
    /// <param name="column">The tile's column, which must lie within the room.</param>
    /// <param name="updates">How many updates its turning pictures have played; zero for the first of them.</param>
    /// <returns>The picture's path; empty for a tile that shows nothing.</returns>
    private string PictureAt(int row, int column, long updates)
    {
        TileDefinition tile = _tiles[row][column];
        string picture = tile.PictureAt(updates);

        // A block is drawn at every tile it covers, as it is now.
        if (_blockAt[row][column] is { } block)
        {
            int size = TileSize;
            int part = (row - block.Rect.Top / size) * (block.Rect.Width / size) + column - block.Rect.Left / size;
            picture = block.PictureNow(picture, part);
        }

        // Over it, the latest reaction a hit on the tile's second block set off and that lives yet (#4388).
        for (int at = _secondBlockReactions.Count - 1; at >= 0; at--)
        {
            Block reaction = _secondBlockReactions[at];
            if (reaction.Rect.Left / TileSize == column && reaction.Rect.Top / TileSize == row && reaction.IsReacting)
                return reaction.PictureNow(picture, 0);
        }

        return picture;
    }

    /// <summary>Raised whenever what its tiles show may have changed: a block broken or grown back, a patch applied or taken back.</summary>
    internal event Action? TilesChanged;

    /// <summary>The row and column of each of its tiles, as they are now, whose kind lights the room about it (<see cref="TileDefinition.Lights"/>).</summary>
    internal IEnumerable<(int Row, int Column)> TilesThatLight()
    {
        for (int row = 0; row < _tiles.Length; row++)
        {
            for (int column = 0; column < _tiles[row].Length; column++)
            {
                if (_tiles[row][column].Lights)
                    yield return (row, column);
            }
        }
    }

    /// <summary>
    /// Has the pieces of its passes over its tiles drawn again where the tiles show something new (or all of them once
    /// its tiles are first shown), and their lights follow, and tells whoever follows its tiles.
    /// </summary>
    /// <param name="only">The row and column of each tile that may show something new; null for every tile.</param>
    private void Redraw(IReadOnlyCollection<(int Row, int Column)>? only = null)
    {
        foreach (Action part in RedrawInParts(only))
            part();
    }

    /// <summary>
    /// The parts of <see cref="Redraw"/>, each done in turn: the layers made and the pieces showing something new found,
    /// those pieces drawn again, and the light on the tiles followed.
    /// </summary>
    /// <param name="only">The row and column of each tile that may show something new; null for every tile.</param>
    private IEnumerable<Action> RedrawInParts(IReadOnlyCollection<(int Row, int Column)>? only)
    {
        IReadOnlyCollection<Vector2I>? changed = null;
        yield return () =>
        {
            TilesChanged?.Invoke();
            MakeLayers();
            changed = ChangedPieces(only);
        };
        yield return () =>
        {
            if (changed is null || changed.Count > 0)
                PiecesChanged?.Invoke(changed);
        };
        yield return () =>
        {
            FollowLight(only);
            ShowBackdropColour();
        };
    }

    /// <summary>
    /// The pieces (<see cref="TileChunks"/>, by row and column of pieces) whose tiles show something other than they did
    /// when last drawn: another picture, another layer, or a shadow cast or no longer cast; null when every piece is to
    /// be drawn, the tiles being shown for the first time. Takes what each tile shows now as what is drawn.
    /// </summary>
    /// <param name="only">The row and column of each tile looked at; null for every tile, as all are the first time.</param>
    private IReadOnlyCollection<Vector2I>? ChangedPieces(IReadOnlyCollection<(int Row, int Column)>? only)
    {
        bool first = _drawnPicture.Length != _tiles.Length;
        if (first)
        {
            _drawnPicture = [.. _tiles.Select(row => new string[row.Length])];
            _drawnInWall = [.. _tiles.Select(row => new bool[row.Length])];
            _drawnCasting = [.. _tiles.Select(row => new bool[row.Length])];
        }

        var changed = new HashSet<Vector2I>();
        foreach ((int row, int column) in first || only is null ? AllTiles() : only)
        {
            string picture = PictureShownAt(row, column);
            bool inWall = LayerOf(row, column) == TerrainLayer.Kind.Wall, casting = CastsShadow(row, column);
            if (!first && picture == _drawnPicture[row][column] && inWall == _drawnInWall[row][column] && casting == _drawnCasting[row][column])
                continue;

            _drawnPicture[row][column] = picture;
            _drawnInWall[row][column] = inWall;
            _drawnCasting[row][column] = casting;
            changed.Add(new Vector2I(column / TileChunks.Size, row / TileChunks.Size));
        }

        return first ? null : changed;
    }

    /// <summary>Every tile's row and column, row by row.</summary>
    internal IEnumerable<(int Row, int Column)> AllTiles()
    {
        for (int row = 0; row < _tiles.Length; row++)
        {
            for (int column = 0; column < _tiles[row].Length; column++)
                yield return (row, column);
        }
    }

    /// <summary>The colour shown wherever nothing of the room is drawn, where the layout gives one: one pixel of it, spread over the room.</summary>
    private Sprite2D? _backdropColour;

    /// <summary>The colour <see cref="_backdropColour"/>'s picture is of; none before it has one.</summary>
    private Color? _backdropShown;

    /// <summary>
    /// Shows the layout's backdrop colour behind everything, over the whole of the room, or takes it away for a
    /// layout that gives none. It is a picture of that one colour, so it takes the terrain's changes of colour with
    /// the tiles.
    /// </summary>
    private void ShowBackdropColour()
    {
        if (_layout?.Backdrop is not { } colour)
        {
            _backdropColour?.Hide();
            return;
        }

        if (_backdropColour is null)
        {
            _backdropColour = new Sprite2D
            {
                Name = "BackdropColour", Centered = false, ZAsRelative = false, ZIndex = RoomDepth.BackdropColour, UseParentMaterial = true,
                LightMask = Backdrop.FarLightMask,
            };
            AddChild(_backdropColour, forceReadableName: false, InternalMode.Back);
        }

        // Its picture is made again only as the colour changes, not each time the tiles are drawn again: a run through a
        // row of speed blocks drew them again on nearly every update (#5237, #5247).
        if (_backdropShown != colour)
        {
            var pixel = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
            pixel.SetPixel(0, 0, colour);
            _backdropColour.Texture = ImageTexture.CreateFromImage(pixel);
            _backdropShown = colour;
        }

        _backdropColour.Scale = new Vector2(_tiles.Length == 0 ? 0 : _tiles[0].Length * TileSize, _tiles.Length * TileSize);
        _backdropColour.Show();
    }
}
