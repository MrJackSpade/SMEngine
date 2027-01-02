using Godot;

namespace Engine.Content;

public sealed partial class ContentLibrary
{
    /// <summary>
    /// The picture at <paramref name="path"/>, as a texture. A picture is loaded once and shared while it is kept
    /// (<see cref="LetGoOfUnusedPictures"/>). A picture with a map
    /// of regions beside it (the same name ending <see cref="RegionMapEnding"/>: greys, each pixel as far from white
    /// as the number of the region the picture's pixel there lies in) is a texture drawn with that map as its
    /// specular texture, which whatever changes its colours region by region reads (<see cref="Ui.Recolouring"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadTexture(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.ByPath.TryGetValue(key, out (Texture2D Texture, int) loaded))
        {
            _textures.ByPath[key] = (loaded.Texture, _textures.Stretch);
            return loaded.Texture;
        }

        PictureSurfaces read = ReadSurfaces(path);

        // The specular texture is the map of regions, read by whatever changes a picture's colours region by region; it
        // gives no shine. Each is drawn at the picture's size in the game's pixels, whatever size its file is (#4759).
        Vector2I? size = Pictures.SizeOf(path);
        Texture2D texture = new CanvasTexture
        {
            DiffuseTexture = Sized(read.Picture, size),
            NormalTexture = Sized(read.Surface, size),
            SpecularTexture = read.Regions is { } regions ? Sized(regions, size) : null,
            SpecularColor = Colors.Black,
        };
        _textures.ByPath[key] = (texture, _textures.Stretch);
        return texture;
    }

    /// <summary>
    /// <paramref name="image"/> as a texture drawn at <paramref name="size"/>, in the game's pixels, where that is not
    /// its own: a picture redrawn at a higher resolution shows its finer detail at the size it is drawn at in the game,
    /// the window being drawn at its own resolution (#4759). Drawn at its own size where it has none given.
    /// </summary>
    /// <param name="image">The picture as its file has it.</param>
    /// <param name="size">The size it is drawn at, in the game's pixels; null for its own.</param>
    private static ImageTexture Sized(Image image, Vector2I? size)
    {
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        if (size is { } drawn && drawn != image.GetSize())
            texture.SetSizeOverride(drawn);
        return texture;
    }

    /// <summary>
    /// What tells one loaded picture from another, for the picture named <paramref name="path"/> (its set of graphics
    /// put in): its file and its map of regions' file, each with the turn it is read by, which names that show the same
    /// pixels with the same map share.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    private string TextureKey(string path) => RegionsOf(path) is { } regions
        ? $"{Stored(path)}|{Stored(regions)}"
        : Stored(path);

    /// <summary>
    /// The picture at <paramref name="path"/> alone, its own colours and clearness, as a shader samples a picture it is
    /// given: the texture <see cref="LoadTexture"/> draws with, without the surface and regions drawn beside it.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadPicture(string path) =>
        ((CanvasTexture)LoadTexture(path)).DiffuseTexture ?? throw new InvalidOperationException($"The picture \"{path}\" has no colours.");

    /// <summary>
    /// Ends a stretch of play (a room's) and begins the next, letting go of each picture kept that nothing draws now
    /// and that was not asked for in the stretch ending: one asked for again is loaded again. Kept for ever, every
    /// picture of a long session stays on the graphics card, until a device runs out of room for them (#4103).
    /// </summary>
    public void LetGoOfUnusedPictures()
    {
        // The library's own hold on a texture is its one reference; a texture drawn by anything has more.
        foreach ((string path, (Texture2D texture, int stretch)) in _textures.ByPath.ToArray())
        {
            if (stretch < _textures.Stretch && texture.GetReferenceCount() <= 1 && !_textures.Kept.Contains(path))
                _textures.ByPath.Remove(path);
        }

        _textures.Stretch++;
    }

    /// <summary>
    /// A picture of a room's tiles as images, four bytes a pixel, as <see cref="LoadTexture"/> makes a texture of them:
    /// the picture, the map of how its surface faces, and its map of regions where it has one beside it. For whatever
    /// packs many pictures into one texture (<see cref="World.TileAtlas"/>) and reads where a tile is drawn. Each is read
    /// once and kept for as long as the library, by it and those made from it, in memory and never on the graphics
    /// card: every room read each of its tiles' pictures from its file as it was entered, twice, most of the time
    /// entering it took (#4439). Whoever asks reads them and changes nothing of them. One redrawn larger is read here a
    /// game pixel to a pixel; what draws it asks for <see cref="TileSurfacesDrawn"/>.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public PictureSurfaces TileSurfaces(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Tiles.TryGetValue(key, out PictureSurfaces? known))
            return known;
        PictureSurfaces read = ReadSurfaces(path, Pictures.SizeOf(path));
        read.Picture.Convert(Image.Format.Rgba8);
        return _textures.Tiles[key] = read;
    }

    /// <summary>
    /// The colours a picture is drawn in, the most used first, its clear pixels passed over: for what a look throws in the
    /// colours of what it came from (#5311), a tile, an enemy or an item. Worked out the first time it is asked for, from the
    /// file the picture is read from now, as the mods laid over the assets have it: a picture of a room's tiles from what
    /// <see cref="TileSurfaces"/> keeps of it, any other read from its file once (<see cref="ReadPicture"/>), never from the
    /// graphics card; and kept until the mods are laid again.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>Each colour once, wholly opaque; a pixel less than half opaque counts as clear.</returns>
    public IReadOnlyList<Color> Palette(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Palettes.TryGetValue(key, out Color[]? known))
            return known;
        byte[] pixels = PixelsOfFile(path, key);
        var used = new Dictionary<int, (int Count, int First)>();
        for (int at = 0; at + 3 < pixels.Length; at += 4)
        {
            if (pixels[at + 3] < 128)
                continue;
            int colour = pixels[at] << 16 | pixels[at + 1] << 8 | pixels[at + 2];
            used[colour] = used.TryGetValue(colour, out (int Count, int First) seen) ? (seen.Count + 1, seen.First) : (1, at);
        }

        // The most used first, and of those used alike, the first met: the same picture gives the same colours each time.
        return _textures.Palettes[key] = [.. used.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Value.First)
            .Select(pair => Color.Color8((byte)(pair.Key >> 16), (byte)(pair.Key >> 8), (byte)pair.Key))];
    }

    /// <summary>
    /// The colour a picture is drawn in on average, each pixel counted by how much of it is drawn: for a look that takes the
    /// colour of a liquid's picture (#5311), as #5267's water does. Worked out the first time it is asked for, from the file
    /// the picture is read from now, as <see cref="Palette"/> is, never from the graphics card; and kept until the mods are
    /// laid again. None for a picture with nothing drawn.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Color? AverageColour(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Averages.TryGetValue(key, out Color? known))
            return known;
        byte[] pixels = PixelsOfFile(path, key);
        float red = 0, green = 0, blue = 0, drawn = 0;
        for (int at = 0; at + 3 < pixels.Length; at += 4)
        {
            float alpha = pixels[at + 3] / 255f;
            (red, green, blue, drawn) = (red + pixels[at] * alpha, green + pixels[at + 1] * alpha, blue + pixels[at + 2] * alpha, drawn + alpha);
        }

        return _textures.Averages[key] = drawn == 0 ? null : new Color(red / drawn / 255f, green / drawn / 255f, blue / drawn / 255f);
    }

    /// <summary>
    /// The picture at <paramref name="path"/> as a thing of the game showed it, for a look that draws it or reads its pixels
    /// (#5311): each colour changed as <paramref name="swaps"/> change it, in the order a thing's change of colours looks
    /// through them (<see cref="Ui.Recolouring.Live"/>), region by region where the picture has a map of regions, the first
    /// change that holds for a pixel shown and its pixel drawn that much less opaque, as the shader that changes a thing's
    /// colours shows it; a limb of it turned as <paramref name="bend"/> says; turned about its middle by <paramref name="tilt"/> degrees, on the game's own pixels, over the
    /// rectangle it then lies within; and mirrored left to right where <paramref name="mirrored"/>. Worked out the first time it is asked
    /// for, from the picture's file and its map of regions as the mods laid over the assets have them, never from the graphics
    /// card; and kept by picture, changes, tilt and mirroring until the mods are laid again, but only the last
    /// <see cref="MostBent"/> or fewer of those with a limb turned, which may turn a little more each update.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <param name="swaps">The changes of colours it was shown with; none for its own colours.</param>
    /// <param name="mirrored">Whether it was shown mirrored left to right.</param>
    /// <param name="tilt">How far it was shown turned about its middle, in degrees clockwise before it was mirrored.</param>
    /// <param name="bend">The limb of it that was shown turned, and where the picture's top left lay from its thing's own place before it was mirrored, which is where the limb's places are measured from; none where it was shown whole.</param>
    public ShownPicture Shown(string path, IReadOnlyList<Shared.ColourSwap> swaps, bool mirrored, int tilt = 0, (Actors.Components.PictureBend Limb, Vector2I Offset)? bend = null)
    {
        ArgumentNullException.ThrowIfNull(swaps);
        path = ForSet(path);
        string key = $"{TextureKey(path)}|{(mirrored ? "mirrored" : "")}|{tilt}|{string.Join(";", swaps.Select(swap => $"{swap.From.ToHtml(false)}>{swap.To.ToHtml(true)}@{swap.Region}"))}";
        if (bend is { } asked ? _textures.ShownBent.TryGetValue((key, asked.Limb, asked.Offset), out ShownPicture? known) : _textures.Shown.TryGetValue(key, out known))
            return known;
        (byte[] pixels, byte[]? regions, Vector2I size) = PixelsAndRegionsOf(path);
        if (bend is { } bent)
            (pixels, regions) = Actors.Components.BentPictures.Of((pixels, regions), size, bent.Limb, mirrored, bent.Offset, bent.Limb.From is { } lent ? PixelsAndRegionsOf(ForSet(lent.Picture)) : null);
        (int width, int height) = (size.X, size.Y);

        Vector2I corner = Vector2I.Zero;
        int?[]? turned = null;
        if (tilt != 0)
        {
            (Rect2I within, turned) = Actors.Components.TurnedPixels.Places(pixels, new Vector2I(width, height), tilt);
            (corner, width, height) = (within.Position, within.Size.X, within.Size.Y);
        }

        var colours = new Color[width * height];
        var drawn = new bool[width * height];
        byte[] shown = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x, to = y * width + (mirrored ? width - 1 - x : x);
                if ((turned is null ? at : turned[at]) is not { } pixel)
                    continue;
                int from = pixel * 4;
                var colour = Color.Color8(pixels[from], pixels[from + 1], pixels[from + 2], pixels[from + 3]);
                int region = regions is null ? 0 : 255 - regions[from];
                foreach (Shared.ColourSwap swap in swaps)
                {
                    if ((swap.Region == Shared.ColourSwap.Everywhere || swap.Region == region)
                        && swap.From.R8 == colour.R8 && swap.From.G8 == colour.G8 && swap.From.B8 == colour.B8)
                    {
                        colour = swap.To with { A = colour.A * swap.To.A };
                        break;
                    }
                }

                (colours[to], drawn[to]) = (colour, pixels[from + 3] >= 128);
                (shown[to * 4], shown[to * 4 + 1], shown[to * 4 + 2], shown[to * 4 + 3]) = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8, (byte)colour.A8);
            }
        }

        Texture2D texture = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, shown));
        var made = new ShownPicture(corner, width, height, colours, drawn, texture);
        if (bend is not { } turnedLimb)
            return _textures.Shown[key] = made;
        if (_textures.ShownBent.Count >= MostBent)
            _textures.ShownBent.Clear();
        return _textures.ShownBent[(key, turnedLimb.Limb, turnedLimb.Offset)] = made;
    }

    /// <summary>The most pictures shown with a limb turned that are kept for looks at once.</summary>
    private const int MostBent = 256;

    /// <summary>
    /// A picture as a thing of the game showed it (<see cref="Shown"/>): where it lies, how wide and high it is, the colour of each of its
    /// pixels as shown, row by row from its top left as it is drawn, whether each is drawn (at least half opaque in the
    /// picture's own file), and the texture a look draws it with.
    /// </summary>
    /// <param name="From">Where its top left lies from the picture's own as it is drawn unturned; nought where it is not tilted.</param>
    /// <param name="Width">How wide it is, in the game's pixels.</param>
    /// <param name="Height">How high it is, in the game's pixels.</param>
    /// <param name="Colours">The colour of each pixel as shown, row by row from the top left.</param>
    /// <param name="Drawn">For each of the same pixels, whether the picture's file has it at least half opaque.</param>
    /// <param name="Texture">The picture as shown, to be drawn.</param>
    public sealed record ShownPicture(Vector2I From, int Width, int Height, IReadOnlyList<Color> Colours, IReadOnlyList<bool> Drawn, Texture2D Texture);

    /// <summary>
    /// The pixels of the picture at <paramref name="path"/> (kept by <paramref name="key"/>), four bytes each, red, green, blue and
    /// how much is drawn: a picture of a room's tiles from what <see cref="TileSurfaces"/> keeps of it, any other read from its
    /// file (<see cref="ReadPicture"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree, its set of graphics put in.</param>
    /// <param name="key">What it is kept by (<see cref="TextureKey"/>).</param>
    private byte[] PixelsOfFile(string path, string key) =>
        (_textures.Tiles.TryGetValue(key, out PictureSurfaces? tile) ? tile.Picture : ReadPicture(path)).GetData();

    /// <summary>
    /// A picture of a room's tiles as images, as <see cref="TileSurfaces"/> reads it, but for drawing: one redrawn larger
    /// than its size in the game's pixels has its file's every pixel (#5100). Such a one is read from its file each time
    /// it is asked for, and whoever asks keeps it: kept here, every tile of a long session would stay in memory at its
    /// larger size.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public PictureSurfaces TileSurfacesDrawn(string path)
    {
        PictureSurfaces read = TileSurfaces(path);
        if (!read.Resized)
            return read;
        PictureSurfaces whole = ReadSurfaces(ForSet(path));
        whole.Picture.Convert(Image.Format.Rgba8);
        return whole;
    }

    /// <summary>
    /// A picture as images, read from its files: the picture, the map of how its surface faces, and its map of regions
    /// where it has one beside it; each at <paramref name="atSize"/>, the picture's size in the game's pixels, where one
    /// is given (<see cref="AtGameSize"/>), or else as its files are.
    /// </summary>
    /// <param name="path">The picture's path in the tree, its set of graphics put in.</param>
    /// <param name="atSize">The size each is brought to, in the game's pixels; null to leave them as their files are.</param>
    private PictureSurfaces ReadSurfaces(string path, Vector2I? atSize = null)
    {
        Image image = ReadImage(path);
        bool resized = atSize is { } size && size != image.GetSize();
        image = AtGameSize(image, atSize);
        string? regions = RegionsOf(path);

        // A map of regions is written in greys, one value a pixel; it is read as every picture is, four bytes a pixel, its
        // grey in each colour.
        Image? regionImage = regions is null ? null : AtGameSize(ReadImage(regions), atSize);
        regionImage?.Convert(Image.Format.Rgba8);

        // Every picture carries a map of how its surface faces, worked out from its own shape and shading, so that a
        // light falling on it picks out its edges and bevels (#3999).
        return new PictureSurfaces(image, SurfaceOf(image), regionImage, resized);
    }

    /// <summary>
    /// The name of the map of regions of the picture named <paramref name="path"/>, beside it, or null where it has none.
    /// Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree; a map of regions itself has none.</param>
    private string? RegionsOf(string path)
    {
        if (!_textures.RegionMaps.TryGetValue(path, out string? regions))
        {
            string beside = Path.ChangeExtension(path, null) + RegionMapEnding;
            _textures.RegionMaps[path] = regions = !path.EndsWith(RegionMapEnding, StringComparison.Ordinal) && Has(beside) ? beside : null;
        }

        return regions;
    }

    /// <summary>
    /// A picture as images: the picture, the map of how its surface faces, and its map of regions or none; and whether the
    /// picture's file is of another size than the one it was read at.
    /// </summary>
    /// <param name="Picture">Its own colours, with nothing of its surface or regions in them.</param>
    /// <param name="Surface">How its surface faces, a normal map of the same size.</param>
    /// <param name="Regions">Its map of regions, a grey for each pixel; null for a picture with none.</param>
    /// <param name="Resized">Whether its file is of another size than the one it was read at.</param>
    public sealed record PictureSurfaces(Image Picture, Image Surface, Image? Regions, bool Resized);

    /// <summary>
    /// The picture at <paramref name="path"/>, read as a plain image with nothing beside it, four bytes a pixel: for a
    /// picture that is light itself rather than something light falls on (a hot room's glow), which needs no map of how
    /// its surface faces, and which its reader changes as it goes. Read each time it is asked for; whoever asks keeps it.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>A new image, at the picture's size in the game's pixels.</returns>
    public Image ReadPicture(string path)
    {
        path = ForSet(path);
        Image image = AtGameSize(ReadImage(path), Pictures.SizeOf(path));
        image.Convert(Image.Format.Rgba8);
        return image;
    }

    /// <summary>
    /// <paramref name="image"/>, a picture read from its file, at <paramref name="size"/>, its size in the game's pixels,
    /// where that is given and is not its own: for code that reads a picture's pixels, which reads them a game pixel to
    /// a pixel however large a player has redrawn the picture (#4812). Each game pixel is read as the file's pixel at
    /// its place, so that a picture redrawn larger pixel for pixel reads as its original, and a map's values (a map of
    /// regions' greys) stay whole. Changed in place.
    /// </summary>
    /// <param name="image">The picture, which is itself changed.</param>
    /// <param name="size">Its size in the game's pixels; null to leave it as it is.</param>
    /// <returns>The same image.</returns>
    private static Image AtGameSize(Image image, Vector2I? size)
    {
        if (size is { } game && game != image.GetSize())
            image.Resize(game.X, game.Y, Image.Interpolation.Nearest);
        return image;
    }

    /// <summary>
    /// The pixels of a picture loaded as a texture (<see cref="LoadTexture"/>, <see cref="LoadPicture"/>, or a map of
    /// one), its own colours where it is drawn with maps beside it, a game pixel to a pixel: at the size it is drawn at
    /// in the game, however large its file (#4812). For code that reads a picture's pixels. A copy, whoever asks keeps it.
    /// </summary>
    /// <param name="texture">The texture, read back from the graphics card.</param>
    public static Image PixelsOf(Texture2D texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        Texture2D own = texture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : texture;
        Image image = own.GetImage() ?? throw new InvalidOperationException("The texture has no pixels to read.");
        return AtGameSize(image, (Vector2I)own.GetSize());
    }

    /// <summary>
    /// What the front part of a picture of a room's tiles, or of what lies behind a room, is named: the picture's
    /// own name with this in place of its ending.
    /// </summary>
    public const string FrontEnding = ".front.png";

    /// <summary>
    /// The name of a picture's emission map, the map most glows go by (<see cref="LoadMapOf"/>): the picture's own pixels
    /// where it gives off light of its own, clear elsewhere (a door cap's surface in its colour, not the metal band
    /// behind it).
    /// </summary>
    public const string EmissionMap = "emission";

    /// <summary>
    /// The map named <paramref name="map"/> of the picture at <paramref name="path"/>, as a texture, or null for a
    /// picture with none: what of the picture glows by that map, beside it named as it is with the map's name before its
    /// ending (<c>x.emission.png</c> beside <c>x.png</c>). A picture may have several, each for a glow of its own: a
    /// flying enemy's jet flame, which lights what is about it, and its eye (<c>eye</c>), which lights nothing. Looked
    /// for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <param name="map">The map's name, as <see cref="EmissionMap"/>.</param>
    public Texture2D? LoadMapOf(string path, string map) => MapOf(path, map) is { } found ? LoadTexture(found) : null;

    /// <summary>The path of the map named <paramref name="map"/> beside the picture at <paramref name="path"/> (<see cref="LoadMapOf"/>), or null where it has none. Looked for once.</summary>
    /// <param name="path">The picture's path in the tree; a map itself has no map of its own name.</param>
    /// <param name="map">The map's name, as <see cref="EmissionMap"/>.</param>
    public string? MapOf(string path, string map)
    {
        path = ForSet(path);
        if (!_textures.Maps.TryGetValue((path, map), out string? found))
        {
            string ending = $".{map}.png";
            string beside = Path.ChangeExtension(path, null) + ending;
            _textures.Maps[(path, map)] = found = !path.EndsWith(ending, StringComparison.Ordinal) && Has(beside) ? beside : null;
        }

        return found;
    }

    /// <summary>
    /// The picture at <paramref name="path"/> as <see cref="LoadTexture"/> makes it, kept for as long as the library and
    /// those made from it: never let go of between rooms. For the player's own pictures, shown in every room, which were
    /// read again, and their surfaces worked out again, as the player came to show each again after a room they did not
    /// show it in (#4439). They are a bounded set, the player's alone, where #4103's leak grew without bound.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadKeptTexture(string path)
    {
        Texture2D texture = LoadTexture(path);
        _textures.Kept.Add(TextureKey(ForSet(path)));
        return texture;
    }

    /// <summary>
    /// The part of the picture at <paramref name="path"/> that lies in front of the things standing in a room, as a
    /// texture, or null for a picture with none: a picture of a room's tiles, or of what lies behind a room, has
    /// that part beside it, named as it is with <see cref="FrontEnding"/> for its ending. Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D? LoadFrontOf(string path)
    {
        return FrontOf(path) is { } front ? LoadTexture(front) : null;
    }

    /// <summary>
    /// The path of the part of the picture at <paramref name="path"/> that lies in front of the things standing in a
    /// room (<see cref="LoadFrontOf"/>), or null for a picture with none. Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree; a front part itself has none.</param>
    public string? FrontOf(string path)
    {
        path = ForSet(path);
        if (_textures.Fronts.TryGetValue(path, out string? known))
            return known;
        string front = Path.ChangeExtension(path, null) + FrontEnding;
        return _textures.Fronts[path] = !path.EndsWith(FrontEnding, StringComparison.Ordinal) && Has(front) ? front : null;
    }

    /// <summary>
    /// The picture named <paramref name="path"/>, read as an image: its file read and turned as the name shows it
    /// (<see cref="PictureNames.TurnOf"/>), or one drawn from its parts (<see cref="DrawnFromParts"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>A new image, as large as its file is.</returns>
    private Image ReadImage(string path)
    {
        if (PartsOf(path) is { } parts)
            return DrawnFromParts(path, parts);
        var image = new Image();
        if (image.LoadPngFromBuffer(ReadFile(path)) != Error.Ok)
            throw new ContentException(path, "is not a picture the game can read.");
        PictureTurns.Turn(image, TurnOf(path));
        return image;
    }

    /// <summary>The parts the picture named <paramref name="path"/> is drawn from; null for one in a file.</summary>
    /// <param name="path">The picture's path in the tree; one a mod lays a file over is in that file.</param>
    private IReadOnlyList<PicturePart>? PartsOf(string path) =>
        Replacement(path) is null && IsPicture(path) ? Pictures.PartsOf(ForSet(path)) ?? LaidBeside(path) : null;

    /// <summary>
    /// The parts of the picture named <paramref name="path"/> where it lies beside a picture the game lays from pieces,
    /// or one the list of names draws from parts (its part in front, a map of it): the picture each piece has beside it by
    /// that name, laid as the piece is, from the pieces that have one, in the tree or in a folder laid over it. So a
    /// picture drawn from another is coloured as that one is, whatever a mod lays over that one. Null for any other name,
    /// where no piece has one, and where a folder laid over the tree holds the picture itself, which is then drawn from none.
    /// </summary>
    /// <param name="path">A picture's path in the tree.</param>
    /// <exception cref="ContentException">Some pieces have a map of regions and some none.</exception>
    private IReadOnlyList<PicturePart>? LaidBeside(string path)
    {
        if ((Pictures.LaidFrom(ForSet(path)) ?? DrawnBeside(path)) is not { Between: { Length: > 0 } between } laid)
            return null;
        PicturePart[] having = [.. laid.Pieces.Select(piece => piece with { Picture = $"{piece.Picture[..^".png".Length]}.{between}.png" }).Where(piece => Has(piece.Picture))];
        if (having.Length > 0 && having.Length != laid.Pieces.Count && (between + ".png").EndsWith(RegionMapEnding, StringComparison.Ordinal))
            throw new ContentException(laid.Pieces[0].Picture, "is laid with pieces of which some have a map of regions and some none.");
        return having.Length > 0 ? having : null;
    }

    /// <summary>
    /// The pieces of the picture <paramref name="path"/> lies beside, where the list of names draws that one from parts, and what
    /// comes between its name and ".png" in this one, as <see cref="PictureNames.LaidFrom"/> says of a laid one. Null for
    /// a name beside no such picture.
    /// </summary>
    /// <param name="path">A picture's path in the tree.</param>
    private (IReadOnlyList<PicturePart> Pieces, string Between)? DrawnBeside(string path)
    {
        string named = ForSet(path);
        int dot = named.IndexOf('.', named.LastIndexOf('/') + 1);
        if (dot < 0 || dot >= named.Length - ".png".Length)
            return null;
        string picture = named[..dot] + ".png";
        return Replacement(picture) is null && Pictures.PartsOf(picture) is { } parts ? (parts, named[(dot + 1)..^".png".Length]) : null;
    }

    /// <summary>
    /// How large the picture named <paramref name="name"/> is in the game's pixels: what the list of names says, or,
    /// for one beside a picture that the list does not name (a map in a folder laid over the tree), that picture's size,
    /// which a picture beside one has. Null where neither says.
    /// </summary>
    /// <param name="name">A picture's path in the tree.</param>
    private Vector2I? GameSizeOf(string name)
    {
        string named = ForSet(name);
        if (Pictures.SizeOf(named) is { } size)
            return size;
        int dot = named.LastIndexOf('.', named.Length - ".png".Length - 1);
        return dot > named.LastIndexOf('/') ? GameSizeOf(named[..dot] + ".png") : null;
    }

    /// <summary>
    /// The picture named <paramref name="path"/> drawn from its parts: each, or the piece of it that is the part, turned by
    /// its turn and laid over those before it where it lies, clear where none is: a picture of no parts is clear all over. It is drawn as many pixels to a game
    /// pixel as the largest of their files has, so that one a player has redrawn larger (#4812) is shown as large as it is.
    /// A map of regions is not clear outside its picture's shape but white, the region that is none: so each part of one
    /// is laid only where the picture it is the map of is drawn, and the whole is white where none is.
    /// </summary>
    /// <param name="path">The picture's path in the tree, whose size in the game's pixels the list of names gives.</param>
    /// <param name="parts">Its parts, the first the furthest beneath.</param>
    private Image DrawnFromParts(string path, IReadOnlyList<PicturePart> parts)
    {
        Vector2I SizeOf(string name) => GameSizeOf(name) ?? throw new ContentException(name, "is drawn from parts, or one of them, but has no size.");
        (PicturePart Part, Image Read, Vector2I Size)[] drawn = [.. parts.Select(part => (part, PartRead(part.Picture), SizeOf(part.Picture)))];
        int scale = drawn.Select(each => Mathf.CeilToInt(Math.Max(each.Read.GetWidth() / (float)each.Size.X, each.Read.GetHeight() / (float)each.Size.Y))).DefaultIfEmpty(1).Max();
        Vector2I size = SizeOf(path) * scale;
        Image whole = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        bool regions = path.EndsWith(RegionMapEnding, StringComparison.Ordinal);
        if (regions)
            whole.Fill(Colors.White);
        Image Laid(PicturePart part, Image read, Vector2I own)
        {
            var scaled = (Image)read.Duplicate();
            if (scaled.GetSize() != own * scale)
                scaled.Resize(own.X * scale, own.Y * scale, Image.Interpolation.Nearest);
            Image piece = part.From is { } from ? scaled.GetRegion(new Rect2I(from.Position * scale, from.Size * scale)) : scaled;
            PictureTurns.Turn(piece, part.Turn);
            return piece;
        }

        foreach ((PicturePart part, Image read, Vector2I own) in drawn)
        {
            Image piece = Laid(part, read, own);
            var all = new Rect2I(Vector2I.Zero, piece.GetSize());
            if (regions)
                whole.BlitRectMask(piece, Laid(part, PartRead(part.Picture[..^RegionMapEnding.Length] + ".png"), own), all, part.At * scale);
            else
                whole.BlendRect(piece, all, part.At * scale);
        }

        return whole;
    }

    /// <summary>The picture named <paramref name="path"/>, which others are drawn from, read once.</summary>
    /// <param name="path">The part's path in the tree.</param>
    /// <returns>The image kept, which the caller changes nothing of.</returns>
    private Image PartRead(string path)
    {
        string name = ForSet(path);
        if (!_textures.Parts.TryGetValue(name, out Image? read))
        {
            read = ReadImage(path);
            read.Convert(Image.Format.Rgba8);
            _textures.Parts[name] = read;
        }

        return read;
    }

    /// <summary>
    /// What tells the picture named <paramref name="path"/> from others: its file and the turn it is read by, or its
    /// name where it is drawn from parts.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    private string Stored(string path) => PartsOf(path) switch
    {
        null => $"{RequireFile(path)}#{TurnOf(path)}",

        // Drawn from one whole picture as it is, it is that picture, and is kept once with it.
        [{ From: null, Turn: PictureTurn.None } whole] when whole.At == Vector2I.Zero && Pictures.SizeOf(ForSet(path)) is { } size
            && Pictures.SizeOf(ForSet(whole.Picture)) == size => Stored(whole.Picture),
        _ => $"parts:{ForSet(path)}",
    };

    /// <summary>How steep a picture's surface is made from the change in its height from pixel to pixel.</summary>
    private const float SurfaceSteepness = 3f;

    /// <summary>
    /// The map of how a picture's surface faces, as a normal map in Godot's convention (right, up and toward the
    /// viewer as red, green and blue). The surface is taken to stand as high as each pixel is opaque, lifted a little
    /// more where it is bright, so a picture's outline and its lighter parts stand up from what is around them. Past its
    /// edge it is read as its mirror within, so its edge rises or falls no more than the picture does there: read as its
    /// edge pixel again, a dithered sheet that goes on into the next tile (falling sand) rose steeply at every tile's edge,
    /// and light showed every tile's edge, a grid (#4416).
    /// </summary>
    /// <param name="picture">The picture, which is not changed.</param>
    private static Image SurfaceOf(Image picture)
    {
        // Read as it is where it is already four bytes a pixel, as a picture read from its file is; otherwise a copy is.
        Image image = picture;
        if (image.IsCompressed() || image.GetFormat() != Image.Format.Rgba8)
        {
            image = (Image)picture.Duplicate();
            if (image.IsCompressed())
                image.Decompress();
            image.Convert(Image.Format.Rgba8);
        }

        int width = image.GetWidth(), height = image.GetHeight();
        byte[] colours = image.GetData();
        var heights = new float[width * height];
        for (int at = 0; at < heights.Length; at++)
        {
            int i = at * 4;
            float bright = (0.299f * colours[i] + 0.587f * colours[i + 1] + 0.114f * colours[i + 2]) / 255f;
            heights[at] = colours[i + 3] / 255f * (0.55f + 0.45f * bright);
        }

        // Worked out in plain arithmetic, a picture's every pixel, as Godot's own normalising works it. Each pixel's
        // neighbours either side are found once for the picture, and its rows are worked out side by side, each only
        // writing its own: a backdrop's map was most of the time its room took to come in (#4439).
        var normals = new byte[width * height * 4];
        int[] lefts = new int[width], rights = new int[width];
        for (int x = 0; x < width; x++)
            (lefts[x], rights[x]) = (Mirrored(x - 1, width), Mirrored(x + 1, width));
        System.Threading.Tasks.Parallel.For(0, height, y => SurfaceRow(heights, normals, lefts, rights, y, width, height));
        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, normals);
    }

    /// <summary>Works out one row, <paramref name="y"/>, of a picture's map of how its surface faces (<see cref="SurfaceOf"/>).</summary>
    /// <param name="heights">How high the surface stands at each pixel, from 0 to 1, row by row.</param>
    /// <param name="normals">Where the row is written: four bytes a pixel, row by row.</param>
    /// <param name="lefts">For each column, the column to its left, mirrored at the edge.</param>
    /// <param name="rights">For each column, the column to its right, mirrored at the edge.</param>
    /// <param name="y">Which row is worked out, 0 being the top; the rows above and below it are read too, mirrored at the edge.</param>
    /// <param name="width">The picture's width, in pixels.</param>
    /// <param name="height">The picture's height, in pixels.</param>
    private static void SurfaceRow(float[] heights, byte[] normals, int[] lefts, int[] rights, int y, int width, int height)
    {
        int row = y * width, above = Mirrored(y - 1, height) * width, below = Mirrored(y + 1, height) * width;
        for (int x = 0; x < width; x++)
        {
            float across = (heights[row + rights[x]] - heights[row + lefts[x]]) * SurfaceSteepness;
            float down = (heights[below + x] - heights[above + x]) * SurfaceSteepness;
            float length = MathF.Sqrt(across * across + down * down + 1);
            int i = (row + x) * 4;
            normals[i] = (byte)Math.Round((-across / length * 0.5f + 0.5f) * 255);
            normals[i + 1] = (byte)Math.Round((down / length * 0.5f + 0.5f) * 255);
            normals[i + 2] = (byte)Math.Round((1 / length * 0.5f + 0.5f) * 255);
            normals[i + 3] = 255;
        }
    }

    /// <summary>A place along a picture <paramref name="length"/> pixels long, one past its edge read as its mirror within.</summary>
    /// <param name="at">The place, which may lie past either edge.</param>
    /// <param name="length">How many pixels there are along it.</param>
    private static int Mirrored(int at, int length) =>
        at < 0 ? Math.Min(-at, length - 1) : at >= length ? Math.Max(2 * length - 2 - at, 0) : at;
}
