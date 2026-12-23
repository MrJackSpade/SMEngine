using Engine.World;
using Godot;

namespace Engine.Looks;

/// <summary>
/// The room's tiles and the picture laid behind it as the game draws them, for the shaders of the passes of its looks that ask for
/// them (#5311, <c>reads_tiles</c>): nothing is drawn again for it. A shader is handed the pages the terrain draws its tiles' pictures from
/// (<see cref="TileAtlas"/>), and a picture of a texel a tile saying where on them the picture each tile was last drawn with lies
/// (<see cref="MapUniform"/>), and another where the part of it drawn in front of the room's things lies
/// (<see cref="FrontMapUniform"/>); and the picture laid behind the room that scrolls with it (<see cref="Backdrop"/>), the part of
/// it in front of the room's things, and where one laying of it lies. Its shaders find a pixel of the room in each by the part
/// every look's shader may take in, <c>look:tiles</c> (<see cref="LookPieces.Tiles"/>). The room's looks hold one only where
/// one of them asks, shared by all that do; its two pictures of the tiles are made the first time a shown look's pass is handed
/// them, and written again only once what the tiles show has changed (a block broken or grown back, a patch, a tile
/// whose pictures turn turning), never each frame. Nothing is read back from the graphics card.
/// </summary>
public sealed partial class LookTiles : Node
{
    /// <summary>The uniform a shader reads where each tile's picture lies by.</summary>
    public const string MapUniform = "look_tile_map";

    /// <summary>The uniform a shader reads where the part in front of each tile's picture lies by.</summary>
    public const string FrontMapUniform = "look_tile_front_map";

    /// <summary>What the uniforms of the pages are named before their number, from nought.</summary>
    public const string PageUniform = "look_tile_page";

    /// <summary>The uniform a shader is told how many of the game's pixels each page is across by, nought for a page there is not.</summary>
    public const string PagesUniform = "look_tile_pages";

    /// <summary>The uniform a shader is told how many of the game's pixels a picture's cell on a page is across by, and its border.</summary>
    public const string CellUniform = "look_tile_cell";

    /// <summary>The uniform a shader is told how many of the room's pixels a tile is across by, as where the room is solid tells it.</summary>
    public const string TileUniform = LookSolid.TileUniform;

    /// <summary>The uniform a shader reads the picture laid behind the room by.</summary>
    public const string BackdropUniform = "look_backdrop";

    /// <summary>The uniform a shader reads the part of that picture in front of the room's things by.</summary>
    public const string BackdropFrontUniform = "look_backdrop_front";

    /// <summary>The uniform a shader is told where in the room one laying of that picture lies by, and its size.</summary>
    public const string BackdropLaidUniform = "look_backdrop_laid";

    /// <summary>The uniform a shader is told by whether there is such a picture, whether it has a part in front, and whether it repeats.</summary>
    public const string BackdropShowsUniform = "look_backdrop_shows";

    /// <summary>How many pages a shader is handed: the pages of the pictures of a room's tiles, as many as their atlas makes.</summary>
    public const int MostPages = 4;

    /// <summary>The room whose tiles they are.</summary>
    private readonly Room _room;

    /// <summary>The two pictures of the tiles as last written, a texel a tile: where each tile's picture lies, and where its part in front does; null until they are first asked for.</summary>
    private ImageTexture? _map, _frontMap;

    /// <summary>Whether what the tiles show may have changed since the two pictures were last worked out.</summary>
    private bool _stale = true;

    /// <summary>Whether it follows the room's tiles as they change (<see cref="Terrain.TilesChanged"/>).</summary>
    private bool _follows;

    /// <summary>The room <paramref name="room"/>'s tiles, worked out only once they are first asked for.</summary>
    /// <param name="room">The room, whose terrain need not be laid yet.</param>
    public LookTiles(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _room = room;
        Name = "Tiles";
    }

    /// <summary>Where each tile's picture lies, as last worked out, row by row, four bytes a tile; and its part in front.</summary>
    internal byte[] Map { get; private set; } = [];

    /// <summary>Where the part in front of each tile's picture lies, as last worked out, laid out as <see cref="Map"/> is.</summary>
    internal byte[] FrontMap { get; private set; } = [];

    /// <summary>What a shader was last handed, so that only what has changed is handed it again.</summary>
    internal sealed class Handed
    {
        /// <summary>The picture of where each tile's picture lies; null for none yet.</summary>
        public Texture2D? Map;

        /// <summary>The picture of where the part in front of each tile's picture lies; null for none yet.</summary>
        public Texture2D? FrontMap;

        /// <summary>The pages the tiles' pictures lie on, by their numbers; null for a page not handed.</summary>
        public Texture2D?[] Pages = new Texture2D?[MostPages];

        /// <summary>How many of the game's pixels each page is across; 0 for a page there is not.</summary>
        public Vector4 PageSizes;

        /// <summary>The picture laid behind the room; null for none yet.</summary>
        public Texture2D? Backdrop;

        /// <summary>The part of that picture in front of the room's things; null for none yet.</summary>
        public Texture2D? BackdropFront;

        /// <summary>Where in the room one laying of that picture lies, and its size (x, y, width, height), in the room's pixels.</summary>
        public Vector4 BackdropLaid;

        /// <summary>Whether there is such a picture, whether it has a part in front, and whether it repeats, each 1 or 0; -1 until it is first told.</summary>
        public Vector3 BackdropShows = new(-1, -1, -1);

        /// <summary>Whether it has been told how many pixels a picture's cell, its border and a tile are across, which never change.</summary>
        public bool Cells;
    }

    /// <summary>Hands <paramref name="shader"/> the tiles and the picture behind the room as they are now, where it was not handed them already (<paramref name="handed"/>).</summary>
    /// <param name="shader">The material of a pass that reads the room's tiles.</param>
    /// <param name="handed">What that material was last handed, brought up to what it is handed now.</param>
    /// <exception cref="ArgumentException">The tiles' pictures lie on more pages than a shader is handed.</exception>
    internal void GiveTo(ShaderMaterial shader, Handed handed)
    {
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(handed);
        Terrain terrain = _room.Terrain;
        Refresh();
        Give(shader, MapUniform, _map!, ref handed.Map);
        Give(shader, FrontMapUniform, _frontMap!, ref handed.FrontMap);
        (IEnumerable<(Texture2D Picture, int Size)> pages, int cell, int inset) = terrain.Atlas;
        int at = 0;
        var sizes = Vector4.Zero;
        foreach ((Texture2D picture, int size) in pages)
        {
            if (at == MostPages)
                throw new ArgumentException($"The pictures of the tiles of {_room.Scene} lie on {pages.Count()} pages, and a shader is handed at most {MostPages}.");
            Give(shader, PageUniform + at, picture, ref handed.Pages[at]);
            sizes[at++] = size;
        }

        if (sizes != handed.PageSizes)
        {
            shader.SetShaderParameter(PagesUniform, sizes);
            handed.PageSizes = sizes;
        }

        if (!handed.Cells)
        {
            shader.SetShaderParameter(CellUniform, new Vector2(cell, inset));
            shader.SetShaderParameter(TileUniform, (float)terrain.TileSize);
            handed.Cells = true;
        }

        GiveBackdrop(shader, handed);
    }

    /// <summary>Hands the picture laid behind the room that scrolls with it, the first such the room holds, as it is shown now.</summary>
    /// <param name="shader">The material of a pass that reads the room's tiles.</param>
    /// <param name="handed">What that material was last handed, brought up to what it is handed now.</param>
    private void GiveBackdrop(ShaderMaterial shader, Handed handed)
    {
        Backdrop? behind = null;
        foreach (Node child in _room.GetChildren())
        {
            if (child is Backdrop { DarkensRoom: false } layer && layer.ScrollShare == Vector2.One && layer.Picture.Length > 0)
            {
                behind = layer;
                break;
            }
        }

        (Texture2D? picture, Texture2D? front, Vector2 laid) = behind?.Shown ?? (null, null, Vector2.Zero);
        picture = Own(picture);
        front = Own(front);
        Vector2 size = picture?.GetSize() ?? Vector2.Zero;
        var shows = new Vector3(picture is null ? 0 : 1, front is null ? 0 : 1, behind is { Repeats: true } ? 1 : 0);
        if (picture is not null)
            Give(shader, BackdropUniform, picture, ref handed.Backdrop);
        if (front is not null)
            Give(shader, BackdropFrontUniform, front, ref handed.BackdropFront);
        var where = new Vector4(laid.X, laid.Y, size.X, size.Y);
        if (where != handed.BackdropLaid)
        {
            shader.SetShaderParameter(BackdropLaidUniform, where);
            handed.BackdropLaid = where;
        }

        if (shows != handed.BackdropShows)
        {
            shader.SetShaderParameter(BackdropShowsUniform, shows);
            handed.BackdropShows = shows;
        }
    }

    /// <summary>A picture as it is drawn, without the maps that may lie beside it.</summary>
    /// <param name="picture">The picture as the game shows it; null for none.</param>
    private static Texture2D? Own(Texture2D? picture) => picture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : picture;

    /// <summary>Hands a shader a picture, where it was not handed that one already.</summary>
    /// <param name="shader">The look's material, whose shader reads the picture.</param>
    /// <param name="uniform">The uniform it reads the picture by.</param>
    /// <param name="picture">The picture it is to read from now on, told from the last by being another object.</param>
    /// <param name="handed">The picture it was last handed by that uniform, which is then <paramref name="picture"/>; null for none yet.</param>
    private static void Give(ShaderMaterial shader, string uniform, Texture2D picture, ref Texture2D? handed)
    {
        if (ReferenceEquals(handed, picture))
            return;
        shader.SetShaderParameter(uniform, picture);
        handed = picture;
    }

    /// <summary>The two pictures of the tiles, made the first time they are asked for, and written again where what the tiles show changed since.</summary>
    private void Refresh()
    {
        Terrain terrain = _room.Terrain;
        if (!_follows)
        {
            terrain.TilesChanged += TilesChanged;
            _follows = true;
        }

        if (!_stale && _map is not null)
            return;
        _stale = false;
        int columns = terrain.Columns, rows = terrain.Rows;
        byte[] map = Places(terrain, columns, rows, front: false), frontMap = Places(terrain, columns, rows, front: true);
        if (_map is not null && map.AsSpan().SequenceEqual(Map) && frontMap.AsSpan().SequenceEqual(FrontMap))
            return;
        _map = Written(_map, columns, rows, map);
        _frontMap = Written(_frontMap, columns, rows, frontMap);
        (Map, FrontMap) = (map, frontMap);
    }

    /// <summary>
    /// Where the picture each tile was last drawn with lies, or its part in front where <paramref name="front"/>, row by row: its
    /// cell across and down on its page, its page's number and one more, and 255, each a byte; all nought where there is none.
    /// </summary>
    /// <param name="terrain">The room's terrain.</param>
    /// <param name="columns">How many tiles across it is.</param>
    /// <param name="rows">How many tiles down it is.</param>
    /// <param name="front">Whether the part in front of the room's things is looked for, and not the whole picture.</param>
    private static byte[] Places(Terrain terrain, int columns, int rows, bool front)
    {
        var places = new byte[columns * rows * 4];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                if (terrain.AtlasPlaceAt(row, column, front) is not { } place)
                    continue;
                int at = (row * columns + column) * 4;
                places[at] = (byte)place.Cell.X;
                places[at + 1] = (byte)place.Cell.Y;
                places[at + 2] = (byte)(place.Page + 1);
                places[at + 3] = 255;
            }
        }

        return places;
    }

    /// <summary>A picture of a texel a tile that holds <paramref name="bytes"/>: the one there was written again, where it is of the same size.</summary>
    /// <param name="picture">The picture there was; null for none.</param>
    /// <param name="columns">How many texels across it is.</param>
    /// <param name="rows">How many texels down it is.</param>
    /// <param name="bytes">What it holds, row by row, four bytes a texel.</param>
    private static ImageTexture Written(ImageTexture? picture, int columns, int rows, byte[] bytes)
    {
        Image image = Image.CreateFromData(columns, rows, false, Image.Format.Rgba8, bytes);
        if (picture is not null && picture.GetSize() == new Vector2(columns, rows))
        {
            picture.Update(image);
            return picture;
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>What the room's tiles show may have changed: the two pictures are worked out again as they are next asked for.</summary>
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
