using Engine.Collision;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Looks;

/// <summary>
/// Where a room's terrain is solid, as a picture for the shaders of its looks that ask for it (#5311, <c>reads_solid</c>): a texel
/// a tile, its red whole where the tile is solid as a look's code is told (<c>solid_at</c>) at any of its pixels, so a slope counts as its
/// tile, and none where it is open; and beside that how far the open goes up and down from each tile (<see cref="Runs"/>), so that a
/// shader asks for it once and does not go along the column tile by tile at every pixel. The room's looks hold one only where one of them asks, shared by all that do; it is made
/// the first time a shown look's pen or pass is handed it, and written again only once the room's tiles have changed (a block
/// broken or grown back, a patch applied or taken back) and what is solid with them, never each frame. Its shaders read it by
/// the part every look's shader may take in, <c>look:solid</c> (<see cref="LookPieces.Solid"/>). Nothing is read back from the
/// graphics card: what it holds is worked out from the terrain, on the computer.
/// </summary>
public sealed partial class LookSolid : Node
{
    /// <summary>The uniform a shader reads it by.</summary>
    public const string TextureUniform = "look_solid";

    /// <summary>The uniform a shader is told how many of the room's pixels a tile is across by.</summary>
    public const string TileUniform = "look_tile_size";

    /// <summary>The room whose terrain it is of.</summary>
    private readonly Room _room;

    /// <summary>The picture as last written, a texel a tile; null until it is first asked for.</summary>
    private ImageTexture? _picture;

    /// <summary>Whether the tiles may have changed since it was last worked out.</summary>
    private bool _stale = true;

    /// <summary>Whether it follows the room's tiles as they change (<see cref="Terrain.TilesChanged"/>).</summary>
    private bool _follows;

    /// <summary>The room <paramref name="room"/>'s solid terrain, worked out only once it is first asked for.</summary>
    /// <param name="room">The room, whose terrain need not be laid yet.</param>
    public LookSolid(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _room = room;
        Name = "Solid";
    }

    /// <summary>Where each tile is solid as it was last worked out, row by row, a byte a tile: 255 for solid and 0 for open.</summary>
    internal byte[] Tiles { get; private set; } = [];

    /// <summary>
    /// Hands <paramref name="shader"/> the picture, as it is now, and how many pixels a tile is across, where it was not handed
    /// that picture already (<paramref name="given"/>, which is then that picture).
    /// </summary>
    /// <param name="shader">The material of a pen or a pass that reads where the room is solid.</param>
    /// <param name="given">The picture that material was last handed; null for none yet.</param>
    internal void GiveTo(ShaderMaterial shader, ref Texture2D? given)
    {
        ArgumentNullException.ThrowIfNull(shader);
        Texture2D picture = Picture();
        if (ReferenceEquals(given, picture))
            return;
        shader.SetShaderParameter(TextureUniform, picture);
        shader.SetShaderParameter(TileUniform, (float)_room.Terrain.TileSize);
        given = picture;
    }

    /// <summary>The picture, made the first time it is asked for, and written again where what is solid changed since.</summary>
    private ImageTexture Picture()
    {
        Terrain terrain = _room.Terrain;
        if (!_follows)
        {
            terrain.TilesChanged += TilesChanged;
            _follows = true;
        }

        if (!_stale && _picture is not null)
            return _picture;
        _stale = false;
        int size = terrain.TileSize, columns = terrain.WidthInPixels / size, rows = terrain.HeightInPixels / size;
        var tiles = new byte[columns * rows];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
                tiles[row * columns + column] = terrain.IsSolidIn(new PixelRect(column * size, row * size, size, size), SlopeTreatment.Wall) ? (byte)255 : (byte)0;
        }

        if (_picture is not null && tiles.AsSpan().SequenceEqual(Tiles))
            return _picture;
        // Whole numbers to 2048 are kept exactly in its halves.
        Image image = Image.CreateFromData(columns, rows, false, Image.Format.Rgbaf, System.Runtime.InteropServices.MemoryMarshal.AsBytes<float>(Runs(tiles, columns)).ToArray());
        image.Convert(Image.Format.Rgbah);
        if (_picture is not null && _picture.GetSize() == new Vector2(columns, rows))
            _picture.Update(image);
        else
            _picture = ImageTexture.CreateFromImage(image);
        Tiles = tiles;
        return _picture;
    }

    /// <summary>
    /// The picture's four numbers for each tile, row by row: 1 where it is solid and 0 where it is open; for an open tile the row
    /// over the nearest solid one above it, one more than that row (so 1 for a run open to the room's top), and the row of the nearest solid one
    /// under it, both 0 for a solid tile; and, the same for all of a column, the row under its lowest open tile, 0 where none is open.
    /// Past the room's edges is solid.
    /// </summary>
    /// <param name="tiles">Where each tile is solid, row by row, 0 for open.</param>
    /// <param name="columns">How many tiles a row has.</param>
    internal static float[] Runs(byte[] tiles, int columns)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        int rows = tiles.Length / columns;
        var runs = new float[tiles.Length * 4];
        for (int column = 0; column < columns; column++)
        {
            int above = -1, below = rows, lowest = 0;
            for (int row = 0; row < rows; row++)
            {
                int tile = row * columns + column;
                if (tiles[tile] != 0)
                {
                    above = row;
                    runs[tile * 4] = 1;
                }
                else
                {
                    runs[tile * 4 + 1] = above + 2;
                    lowest = row + 1;
                }
            }

            for (int row = rows - 1; row >= 0; row--)
            {
                int tile = row * columns + column;
                if (tiles[tile] != 0)
                    below = row;
                else
                    runs[tile * 4 + 2] = below;
                runs[tile * 4 + 3] = lowest;
            }
        }

        return runs;
    }

    /// <summary>The room's tiles may have changed: it is worked out again as it is next asked for.</summary>
    private void TilesChanged() => _stale = true;

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (_follows)
            _room.Terrain.TilesChanged -= TilesChanged;
        // Back in the tree, it follows them again from the tiles as they are then.
        (_follows, _stale) = (false, true);
    }
}
