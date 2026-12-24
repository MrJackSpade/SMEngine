using Engine.Content;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// Pictures with a limb turned about its joint (<see cref="PictureBend"/>), made as they are asked for. A turned limb keeps
/// to the picture's own pixels and colours, so whatever looks a colour up in the picture still finds it; it is turned as
/// <see cref="TurnedPixels"/> turns a whole picture, so its outlines stay whole lines.
/// </summary>
internal static class BentPictures
{
    /// <summary>How many bends of one picture are kept before all of them are let go, to be made again as asked.</summary>
    private const int KeptOfEach = 256;

    /// <summary>A surface's colour where it slopes no way.</summary>
    private static readonly Color Flat = new(0.5f, 0.5f, 1);

    /// <summary>What a bent picture is made of besides the texture bent.</summary>
    /// <param name="Picture">The picture whose limb it is.</param>
    /// <param name="Bend">How the limb is turned.</param>
    /// <param name="Mirrored">Whether the picture is shown mirrored.</param>
    /// <param name="Offset">Where the picture's top-left corner lies before it is mirrored.</param>
    private readonly record struct Key(Texture2D Picture, PictureBend Bend, bool Mirrored, Vector2 Offset);

    /// <summary>The bends made of each picture, or map of one.</summary>
    private static readonly PerPicture<Dictionary<Key, Texture2D>> Made = new();

    /// <summary>Which pixel of a picture each place of it made finer shows, for each picture a limb was turned from.</summary>
    private static readonly PerPicture<int[]> FinerPictures = new();

    /// <summary>What a bend does to a picture, place by place.</summary>
    /// <param name="Cut">Whether the limb is cut out there, row by row.</param>
    /// <param name="Shows">The pixel of the limb's picture that turns onto each place, its row times that picture's width and its column; none where the limb does not.</param>
    /// <param name="Turn">How far the limb's slopes turn in the picture's own pixels, in radians clockwise.</param>
    /// <param name="Mirrored">Whether the limb is mirrored before it is turned.</param>
    private sealed record Shape(bool[] Cut, int?[] Shows, float Turn, bool Mirrored);

    /// <summary>
    /// <paramref name="texture"/> with the limb <paramref name="bend"/> gives of <paramref name="picture"/> turned: the
    /// picture itself, its surface and regions bent with it and the surface's slopes turned, so light falls on the limb as
    /// on the rest; or a map of the picture, bent as the picture is. The texture as it is where it is not the picture's size.
    /// </summary>
    /// <param name="texture">What is drawn: the picture, the part of it in front or a map of it.</param>
    /// <param name="picture">The picture whose limb it is.</param>
    /// <param name="bend">How the limb is turned.</param>
    /// <param name="mirrored">Whether the picture is shown mirrored left to right about the visual's origin.</param>
    /// <param name="offset">Where the picture's top-left corner lies from the visual's origin before it is mirrored.</param>
    /// <param name="limbPicture">The picture the limb is borrowed from; none where it is the picture's own.</param>
    public static Texture2D Of(Texture2D texture, Texture2D picture, PictureBend bend, bool mirrored, Vector2 offset, Texture2D? limbPicture)
    {
        if (texture.GetSize() != picture.GetSize())
            return texture;
        var key = new Key(picture, bend, mirrored, offset);
        if (!Made.TryGetValue(texture, out Dictionary<Key, Texture2D>? bends))
            Made[texture] = bends = [];
        if (bends.TryGetValue(key, out Texture2D? known))
            return known;

        int[] colours = ColoursOf(picture), limbColours = limbPicture is null ? colours : ColoursOf(limbPicture);
        Texture2D from = limbPicture ?? picture;
        Shape shape = ShapeOf(colours, (Vector2I)picture.GetSize(), bend, mirrored, offset, limbColours, (Vector2I)from.GetSize(), () => FinerOf(from, limbColours, (Vector2I)from.GetSize()));
        // A borrowed limb has nothing to show in a map of the picture it is drawn in.
        Texture2D? limbs = limbPicture is null ? texture : ReferenceEquals(texture, picture) ? limbPicture : null;
        if (bends.Count >= KeptOfEach)
            bends.Clear();
        return bends[key] = Bent(texture, limbs, shape, bend.Leans);
    }

    /// <summary>
    /// A picture bent, from the pixels of its file: for a look, which is handed what a thing shows worked out from its file
    /// and never from the graphics card. Its limb, and the regions that lies in, are the ones <see cref="Of"/> draws.
    /// </summary>
    /// <param name="picture">The picture's pixels and those of its map of regions, four bytes each; no regions where it has none.</param>
    /// <param name="size">Its width and height, in pixels.</param>
    /// <param name="bend">How its limb is turned.</param>
    /// <param name="mirrored">Whether it is shown mirrored.</param>
    /// <param name="offset">Where its top-left corner lies before it is mirrored.</param>
    /// <param name="borrowed">The same of the picture the limb is borrowed from, and its size; none for its own.</param>
    /// <returns>The pixels, and regions where the picture has them, bent.</returns>
    internal static (byte[] Pixels, byte[]? Regions) Of((byte[] Pixels, byte[]? Regions) picture, Vector2I size, PictureBend bend, bool mirrored, Vector2 offset, (byte[] Pixels, byte[]? Regions, Vector2I Size)? borrowed)
    {
        (byte[] limb, byte[]? limbRegions, Vector2I limbSize) = borrowed ?? (picture.Pixels, picture.Regions, size);
        int[] limbColours = TurnedPixels.ColoursOf(limb);
        Shape shape = ShapeOf(TurnedPixels.ColoursOf(picture.Pixels), size, bend, mirrored, offset, limbColours, limbSize, () => TurnedPixels.Finer(limbColours, limbSize));

        // Clear where the limb was cut out, and where what it is taken from has no such layer.
        byte[] Bent(byte[] own, byte[]? limbs)
        {
            byte[] bent = [.. own];
            for (int place = 0; place < shape.Cut.Length; place++)
            {
                if (shape.Shows[place] is { } pixel && limbs is not null)
                    Array.Copy(limbs, pixel * 4, bent, place * 4, 4);
                else if (shape.Cut[place] || shape.Shows[place] is not null)
                    Array.Clear(bent, place * 4, 4);
            }

            return bent;
        }

        return (Bent(picture.Pixels, limb), picture.Regions is { } regions ? Bent(regions, limbRegions) : null);
    }

    /// <summary>Works out where the limb is cut out of the picture, and which of its pixels turns onto each place.</summary>
    /// <param name="colours">The colour of each pixel of the picture bent, nought where nothing is seen.</param>
    /// <param name="size">Its width and height, in pixels.</param>
    /// <param name="bend">How its limb is turned.</param>
    /// <param name="mirrored">Whether it is shown mirrored.</param>
    /// <param name="offset">Where its top-left corner lies before it is mirrored.</param>
    /// <param name="limbColours">The colours of the picture the limb is taken from, borrowed or its own.</param>
    /// <param name="limbSize">That picture's width and height, in pixels.</param>
    /// <param name="finerOf">Which of that picture's pixels each place of it made finer shows, asked for a limb that turns.</param>
    private static Shape ShapeOf(int[] colours, Vector2I size, PictureBend bend, bool mirrored, Vector2 offset, int[] limbColours, Vector2I limbSize, Func<int[]> finerOf)
    {
        Vector2 InPicture(Vector2 at) => new Vector2(mirrored ? -at.X : at.X, at.Y) - offset;
        Vector2 joint = InPicture(bend.Joint);
        Vector2[] limb = [.. bend.Limb.Select(corner => InPicture(bend.Joint + corner))];
        float angle = mirrored ? -bend.Angle : bend.Angle;
        float lean = MathF.Tan(angle);

        (Vector2 limbJoint, Vector2[] limbShape, bool turnsOver) = bend.From is { } from
            ? (from.Joint, from.Limb, from.Mirrored) : (joint, limb, false);
        int[]? finer = bend.Leans ? null : finerOf();

        var cut = new bool[colours.Length];
        var shows = new int?[colours.Length];
        for (int place = 0; place < colours.Length; place++)
        {
            Vector2 at = new Vector2(place % size.X, place / size.X) + new Vector2(0.5f, 0.5f);
            cut[place] = Geometry2D.IsPointInPolygon(at, limb);
            if (bend.Behind && !cut[place] && colours[place] != 0)
                continue;
            Vector2 off = at - joint;
            off = bend.Leans ? new Vector2(off.X + MathF.Round(off.Y * lean), off.Y) : off.Rotated(-angle);
            Vector2 under = limbJoint + (turnsOver ? new Vector2(-off.X, off.Y) : off);
            if (under.X < 0 || under.Y < 0 || under.X >= limbSize.X || under.Y >= limbSize.Y || !Geometry2D.IsPointInPolygon(under, limbShape))
                continue;
            // Made finer, a pixel's corner may be its neighbour's: all its layers are read from that pixel.
            int pixel = finer is null ? (int)under.Y * limbSize.X + (int)under.X
                : finer[(int)(under.Y * TurnedPixels.FinerBy) * limbSize.X * TurnedPixels.FinerBy + (int)(under.X * TurnedPixels.FinerBy)];
            if (limbColours[pixel] != 0)
                shows[place] = pixel;
        }

        return new Shape(cut, shows, angle, turnsOver);
    }

    /// <summary>The picture, or a map of it, bent: its colours, and the surface and regions it is drawn with where it has them.</summary>
    /// <param name="texture">What is bent.</param>
    /// <param name="limbs">What the limb is taken from; none where the limb has nothing to show in it, and is left clear.</param>
    /// <param name="shape">What the bend does, place by place.</param>
    /// <param name="leans">Whether the limb leans, its slopes left as they are.</param>
    private static Texture2D Bent(Texture2D texture, Texture2D? limbs, Shape shape, bool leans)
    {
        ImageTexture colours = Layer(texture, limbs, shape, Colors.Transparent, turnsSlopes: false);
        if (texture is not CanvasTexture whole)
            return colours;
        var limbWhole = limbs as CanvasTexture;
        return new CanvasTexture
        {
            DiffuseTexture = colours,
            NormalTexture = whole.NormalTexture is { } surface ? Layer(surface, SameSize(limbWhole?.NormalTexture, limbs), shape, Flat, turnsSlopes: !leans) : null,
            SpecularTexture = whole.SpecularTexture is { } regions ? Layer(regions, SameSize(limbWhole?.SpecularTexture, limbs), shape, Colors.Transparent, turnsSlopes: false) : null,
            SpecularColor = whole.SpecularColor,
            SpecularShininess = whole.SpecularShininess,
            TextureFilter = whole.TextureFilter,
            TextureRepeat = whole.TextureRepeat,
        };
    }

    /// <summary><paramref name="map"/> where it is as large as the picture it belongs to, so a place in one is that place in the other; else none.</summary>
    /// <param name="map">A map drawn with a picture.</param>
    /// <param name="of">The picture.</param>
    private static Texture2D? SameSize(Texture2D? map, Texture2D? of) => map is not null && of is not null && map.GetSize() == of.GetSize() ? map : null;

    /// <summary>
    /// One layer of a picture bent. A surface's slopes turn, and mirror, with the limb: its green is up, so a turn clockwise
    /// on the screen turns its slopes the other way about in red and green.
    /// </summary>
    /// <param name="own">The layer as it is; left so where it is not the picture's size.</param>
    /// <param name="limbs">The same layer of what the limb is taken from; none for a limb with nothing in it.</param>
    /// <param name="shape">What the bend does, place by place.</param>
    /// <param name="clear">What is left where the limb is cut out.</param>
    /// <param name="turnsSlopes">Whether the layer is a surface whose slopes turn with the limb.</param>
    private static ImageTexture Layer(Texture2D own, Texture2D? limbs, Shape shape, Color clear, bool turnsSlopes)
    {
        // Its own copy: without a graphics card, a texture gives its very pixels.
        Image pixels = PixelsOf(own), bent = (Image)pixels.Duplicate();
        int width = bent.GetWidth();
        if (width * bent.GetHeight() != shape.Cut.Length)
            return ImageTexture.CreateFromImage(bent);
        Image? limb = limbs is null ? null : ReferenceEquals(limbs, own) ? pixels : PixelsOf(limbs);
        for (int place = 0; place < shape.Cut.Length; place++)
        {
            Color? drawn = shape.Cut[place] ? clear : null;
            if (shape.Shows[place] is { } pixel)
            {
                Color colour = limb?.GetPixel(pixel % limb.GetWidth(), pixel / limb.GetWidth()) ?? clear;
                if (turnsSlopes && limb is not null)
                {
                    var slope = new Vector2(colour.R * 2 - 1, colour.G * 2 - 1);
                    slope = (shape.Mirrored ? new Vector2(-slope.X, slope.Y) : slope).Rotated(-shape.Turn);
                    colour = new Color((slope.X + 1) / 2, (slope.Y + 1) / 2, colour.B, colour.A);
                }

                drawn = colour;
            }

            if (drawn is { } shown)
                bent.SetPixel(place % width, place / width, shown);
        }

        return ImageTexture.CreateFromImage(bent);
    }

    /// <summary>Which pixel of <paramref name="picture"/> each place of it made finer shows (<see cref="TurnedPixels.Finer"/>), worked out once.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="colours">The colour of each of its pixels.</param>
    /// <param name="size">Its width and height, in pixels.</param>
    private static int[] FinerOf(Texture2D picture, int[] colours, Vector2I size)
    {
        if (!FinerPictures.TryGetValue(picture, out int[]? finer))
            FinerPictures[picture] = finer = TurnedPixels.Finer(colours, size);
        return finer;
    }

    /// <summary>The colour of each pixel of <paramref name="picture"/> as one number, nought where nothing is seen.</summary>
    /// <param name="picture">The picture.</param>
    private static int[] ColoursOf(Texture2D picture) => TurnedPixels.ColoursOf(PixelsOf(picture).GetData());

    /// <summary>The pixels of <paramref name="picture"/>, four bytes each, only to be read.</summary>
    /// <param name="picture">The picture, or a map of one.</param>
    private static Image PixelsOf(Texture2D picture)
    {
        Image image = ContentLibrary.PixelsOf(picture);
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        return image;
    }
}
