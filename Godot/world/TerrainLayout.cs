using Engine.Content;

namespace Engine.World;

/// <summary>
/// A room's tile layout as its file gives it: the tile size, what each letter stands for, the grid of letters, and
/// any named patches. The file is a grid a person can read: one line of text per row of tiles, one letter per tile.
/// </summary>
/// <remarks>
/// <code>
/// {
///   "tile_size": 16,
///   "backdrop": "000000",
///   "tiles": {
///     ".": { "kind": "empty" },
///     "#": { "kind": "solid", "picture": "tiles/rock.png" },
///     "R": { "kind": "solid", "picture": "tiles/rock.png", "turn": 1 },
///     "/": { "kind": "slope", "solid": [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16], "share": 192, "holds": "middle" },
///     "S": { "kind": "block", "block": "blocks/shot.json" },
///     "~": { "kind": "empty", "pictures": ["tiles/lava_1.png", "tiles/lava_2.png"], "updates": 10 },
///     "z": { "kind": "solid", "pictures": ["tiles/zap_1.png", "tiles/zap_2.png"], "updates": 4, "lights": true },
///     "w": { "kind": "empty", "picture": "tiles/rock.png", "seen": "" },
///     "e": { "kind": "empty", "continues": [1, 0] }
///   },
///   "rows": [
///     "........",
///     "...../##",
///     "########"
///   ],
///   "patches": {
///     "bridge gone": { "column": 2, "row": 2, "rows": ["...."] }
///   },
///   "halfway": [
///     { "column": 5, "row": 0, "block": "blocks/shot.json" }
///   ]
/// }
/// </code>
/// </remarks>
public sealed class TerrainLayout
{
    /// <summary>A layout of what has been read and checked (<see cref="From"/>).</summary>
    /// <param name="tileSize">The width and height of a tile, in pixels.</param>
    /// <param name="tiles">The tiles, by row then column, every row as long.</param>
    /// <param name="patches">The patches, by name, each lying inside the layout.</param>
    /// <param name="graphics">The name of the set of graphics it is drawn with; empty for none.</param>
    /// <param name="backdrop">The colour behind the room; null for none.</param>
    /// <param name="halfway">The data file of the block a read halfway through each tile finds, for the tiles that have one.</param>
    private TerrainLayout(int tileSize, TileDefinition[][] tiles, IReadOnlyDictionary<string, TerrainPatch> patches, string graphics, Godot.Color? backdrop,
        IReadOnlyDictionary<(int Column, int Row), string> halfway)
    {
        TileSize = tileSize;
        Tiles = tiles;
        Patches = patches;
        SecondBlocks = halfway;
        Graphics = graphics;
        Backdrop = backdrop;
    }

    /// <summary>
    /// The colour shown wherever nothing of the room is drawn, which its data gives as "backdrop" in six hexadecimal
    /// digits; null for a layout that gives none, behind which nothing is drawn at all.
    /// </summary>
    public Godot.Color? Backdrop { get; }

    /// <summary>
    /// The name of the set of graphics the layout is drawn with, which its data gives as "graphics"; empty when it
    /// gives none. Things in the room that look different from one set to another are drawn with this one.
    /// </summary>
    public string Graphics { get; }

    /// <summary>The width and height of a tile, in pixels.</summary>
    public int TileSize { get; }

    /// <summary>The tiles, by row then column.</summary>
    public TileDefinition[][] Tiles { get; }

    /// <summary>The named patches.</summary>
    public IReadOnlyDictionary<string, TerrainPatch> Patches { get; }

    /// <summary>
    /// The second blocks of tiles, by the tile's column and row, each the data file of its block type ("halfway"): a
    /// block a tile has beside its own, which only a hit that asks for it lands on (<see cref="Terrain.TakeHitOnSecondBlock"/>).
    /// </summary>
    public IReadOnlyDictionary<(int Column, int Row), string> SecondBlocks { get; }

    /// <summary>How many columns of tiles the layout has.</summary>
    public int Columns => Tiles[0].Length;

    /// <summary>How many rows of tiles the layout has.</summary>
    public int Rows => Tiles.Length;

    /// <summary>The layout the data file at <paramref name="path"/> writes.</summary>
    /// <param name="content">The library the file is read through, with any mods laid over it.</param>
    /// <param name="path">The file's path in the assets, which an error names.</param>
    /// <exception cref="ContentException">The file cannot be read, or its values cannot make one.</exception>
    public static TerrainLayout Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        TerrainLayoutData data = content.Data<TerrainLayoutData>(path);
        return ContentLibrary.Made(path, () => From(data));
    }

    /// <summary>The layout <paramref name="data"/> writes.</summary>
    /// <param name="data">The file's values, as read and not yet checked against each other.</param>
    /// <exception cref="InvalidDataException">A tile, a row, a patch or a read halfway through is not one the layout can hold.</exception>
    public static TerrainLayout From(TerrainLayoutData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        int tileSize = data.TileSize;
        if (tileSize <= 0)
            throw new InvalidDataException($"A layout gives its tile size as {tileSize}, where it must be a positive number of pixels.");

        var legend = new Dictionary<char, TileDefinition>();
        foreach ((string letter, TileData tile) in data.Tiles)
        {
            if (letter.Length != 1)
                throw new InvalidDataException($"The tile \"{letter}\" is named by more than one letter; a tile is named by exactly one.");
            TileDefinition read = ReadTile(letter, tile, tileSize);
            if (tile.Pictures is { } pictures)
            {
                // A tile that moves as it is looked at names its pictures in turn, and how long each shows.
                int updates = tile.Updates ?? 0;
                if (updates <= 0 || pictures.Count == 0)
                    throw new InvalidDataException($"The tile \"{letter}\" names pictures to step through, but none, or no positive number of updates for each.");
                read = read with { Frames = [.. pictures.Select(picture => Content.PictureNames.Turned(picture, TurnOf(letter, tile)))], FrameUpdates = updates };
            }

            // A tile's glow may light the room about it: an elevator platform's zaps and lamps (#4570).
            if (tile.Lights is { } lights)
                read = read with { Lights = lights };

            // A tile may look otherwise to a revealing ability: a wall that is air shows as nothing.
            if (tile.Seen is { } seen)
                read = read with { SeenPicture = seen };

            // An open tile may continue another: it is met as the tile it leads to.
            if (tile.Continues is { } way)
            {
                if (read.Kind != TileKind.Empty || way.Count != 2 || (way[0] == 0 && way[1] == 0))
                    throw new InvalidDataException($"The tile \"{letter}\" continues another, and must be an open tile's two steps, across and down, to it.");
                read = read with { Continues = new Godot.Vector2I(way[0], way[1]) };
            }

            legend[letter[0]] = read;
        }

        TileDefinition[][] tiles = ReadRows(data.Rows, legend);
        if (tiles.Length == 0)
            throw new InvalidDataException("A layout has no rows.");

        var patches = new Dictionary<string, TerrainPatch>(StringComparer.Ordinal);
        foreach ((string name, TerrainPatchData patch) in data.Patches ?? [])
        {
            var read = new TerrainPatch(patch.Column, patch.Row, ReadRows(patch.Rows, legend));
            if (read.Tiles.Length == 0 || read.Column < 0 || read.Row < 0 ||
                read.Row + read.Tiles.Length > tiles.Length || read.Column + read.Tiles[0].Length > tiles[0].Length)
                throw new InvalidDataException($"The patch \"{name}\" does not lie inside the layout.");
            patches[name] = read;
        }

        Godot.Color? backdrop = data.Backdrop is { } colour ? Ui.ColourChange.ReadColour(colour) : null;

        var halfway = new Dictionary<(int Column, int Row), string>();
        foreach (HalfwayReadData read in data.Halfway ?? [])
        {
            (int column, int row) = (read.Column, read.Row);
            if (column < 0 || row < 0 || row >= tiles.Length || column >= tiles[0].Length)
                throw new InvalidDataException($"The read halfway through at column {column}, row {row} does not lie inside the layout.");
            if (!halfway.TryAdd((column, row), read.Block))
                throw new InvalidDataException($"The read halfway through at column {column}, row {row} names a tile another already names.");
        }

        return new TerrainLayout(tileSize, tiles, patches, data.Graphics ?? "", backdrop, halfway);
    }

    /// <summary>Reads what one letter stands for.</summary>
    /// <param name="letter">The letter, which an error names.</param>
    /// <param name="tile">What the file says of it.</param>
    /// <param name="tileSize">The width and height of a tile, in pixels, which a slope's columns are held to.</param>
    /// <returns>Its kind, shape, block and picture; the pictures it steps through, its light, how sight shows it and what it continues are added by <see cref="From"/>.</returns>
    /// <exception cref="InvalidDataException">What the file says cannot make a tile of its kind.</exception>
    private static TileDefinition ReadTile(string letter, TileData tile, int tileSize)
    {
        TileKind kind = tile.Kind;

        // A tile names its picture and how that is turned (#5554): what it shows is the picture so turned, a picture as any.
        string picture = tile.Picture is { Length: > 0 } named ? Content.PictureNames.Turned(named, TurnOf(letter, tile)) : "";
        switch (kind)
        {
            case TileKind.Empty:
            case TileKind.Solid:
                return new TileDefinition(kind, null, "", 1, 1, picture);
            case TileKind.Slope:
                int[] solid = [.. tile.Solid ?? throw Problem("is a slope that gives no solid columns")];
                if (solid.Length != tileSize)
                    throw Problem($"must list {tileSize} solid columns, one per pixel of a tile's width");
                if (solid.Any(pixels => pixels < -tileSize || pixels > tileSize))
                    throw Problem($"must hold up to {tileSize} in each solid column, or as far as {-tileSize} for a surface beyond the tile");
                bool fromTop = tile.From == SlopeAnchor.Top;
                int share = tile.Share ?? SlopeShape.WholeShare;
                if (share is < 1 or > SlopeShape.WholeShare)
                    throw Problem($"must give a share of 1 through {SlopeShape.WholeShare}, the 256ths of a move along the slope that get through");
                bool holdsMiddle = tile.Holds is not null;
                if (holdsMiddle && tile.Holds != "middle")
                    throw Problem("must hold \"middle\", for a slope that holds things up by their middle, or leave holds out");
                int step = tile.Step ?? 1;
                if (step < 1 || step > tileSize)
                    throw Problem($"must give a step of 1 through {tileSize}, the pixels of each step the shape is cut in");
                return new TileDefinition(kind, new SlopeShape(solid, fromTop, share, holdsMiddle, step), "", 1, 1, picture);
            case TileKind.Block:
                int width = tile.Width ?? 1;
                int height = tile.Height ?? 1;
                if (width < 1 || height < 1)
                    throw Problem("is a block of no tiles: its width and height are each at least 1");
                return new TileDefinition(kind, null, tile.Block ?? throw Problem("is a block that names no block"), width, height, picture);
            default:
                throw Problem("is not a kind of tile");
        }

        InvalidDataException Problem(string what) => new($"The tile \"{letter}\" {what}.");
    }

    /// <summary>How the tile <paramref name="tile"/> says its pictures are turned in themselves.</summary>
    /// <param name="letter">Its letter, for an error.</param>
    /// <param name="tile">The tile as its file writes it.</param>
    /// <exception cref="InvalidDataException">The turn is none of the eight.</exception>
    private static Content.PictureTurn TurnOf(string letter, TileData tile) => tile.Turn is null or (>= 0 and <= 7)
        ? (Content.PictureTurn)(tile.Turn ?? 0)
        : throw new InvalidDataException($"The tile \"{letter}\" turns its picture by {tile.Turn}, where a turn is 0 through 7.");

    /// <summary>Reads a grid of letters into tiles.</summary>
    /// <param name="rows">The rows from the top, a letter a tile; every one as long as the first.</param>
    /// <param name="legend">What each letter stands for.</param>
    /// <returns>The tiles, by row then column.</returns>
    /// <exception cref="InvalidDataException">A row is of another length, or uses a letter the legend has not.</exception>
    private static TileDefinition[][] ReadRows(List<string> rows, Dictionary<char, TileDefinition> legend)
    {
        var read = new List<TileDefinition[]>();
        foreach (string letters in rows)
        {
            if (read.Count > 0 && letters.Length != read[0].Length)
                throw new InvalidDataException($"Row {read.Count} is {letters.Length} tiles wide, but the first row is {read[0].Length}.");
            read.Add(letters.Select(letter => legend.TryGetValue(letter, out TileDefinition? tile)
                ? tile
                : throw new InvalidDataException($"Row {read.Count} uses the letter \"{letter}\", which \"tiles\" does not define.")).ToArray());
        }

        return [.. read];
    }
}
