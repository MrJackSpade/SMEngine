using Engine.Content;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// The shapes pictures shown turned are drawn on (<see cref="Shared.TimelineStep.Tilt"/>): a square on the game's own
/// pixels for each one the turned picture covers, showing one pixel of the picture. So a turned picture stays on the
/// game's pixels at whatever size the game is shown, where turning the drawing would turn its pixels too; and whatever is
/// looked up by where in the picture it is, as a change of its colours is, still finds its place.
/// </summary>
internal static class TurnedPixels
{
    /// <summary>How many times a picture is doubled in size before it is turned.</summary>
    private const int Doublings = 3;

    /// <summary>How many times finer than the picture what <see cref="Finer"/> gives is, across and down.</summary>
    internal const int FinerBy = 1 << Doublings;

    /// <summary>The shapes each picture is drawn on turned, by how many degrees: several things may show one picture, each turned its own way.</summary>
    private static readonly PerPicture<Dictionary<int, ArrayMesh>> Shapes = new();

    /// <summary>The shape <paramref name="picture"/>, or a map of it, is drawn on turned by <paramref name="tilt"/> degrees about its middle, from where its top-left corner lies unturned.</summary>
    /// <param name="picture">The picture, or a map of it the same size.</param>
    /// <param name="tilt">How far it is turned, in degrees clockwise.</param>
    public static ArrayMesh Of(Texture2D picture, int tilt)
    {
        if (!Shapes.TryGetValue(picture, out Dictionary<int, ArrayMesh>? shapes))
            Shapes[picture] = shapes = [];
        if (shapes.TryGetValue(tilt, out ArrayMesh? known))
            return known;
        Image image = ContentLibrary.PixelsOf(picture);
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        Vector2I size = image.GetSize();
        var corners = new List<Vector2>();
        var from = new List<Vector2>();
        foreach ((Vector2I at, Vector2I pixel) in Covered(ColoursOf(image.GetData()), size, tilt))
        {
            foreach (Vector2 corner in (Vector2[])[at, at + Vector2.Right, at + Vector2.One, at, at + Vector2.One, at + Vector2.Down])
            {
                corners.Add(corner);
                from.Add((pixel + new Vector2(0.5f, 0.5f)) / size);
            }
        }

        var shape = new ArrayMesh();
        if (corners.Count > 0)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = corners.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = from.ToArray();
            shape.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }

        return shapes[tilt] = shape;
    }

    /// <summary>
    /// A picture of <paramref name="size"/>, its <paramref name="pixels"/> four bytes each, turned by <paramref name="tilt"/>
    /// degrees about its middle as <see cref="Of"/> draws it: the rectangle about the same middle it lies within, from where
    /// its top-left corner lies unturned, and which pixel of the picture shows at each place of that, row by row; none where
    /// nothing is seen.
    /// </summary>
    /// <param name="pixels">The picture's pixels, row by row, red, green, blue and alpha a byte each.</param>
    /// <param name="size">The picture's width and height, in pixels.</param>
    /// <param name="tilt">How far it is turned, in degrees clockwise.</param>
    internal static (Rect2I Within, int?[] Shows) Places(byte[] pixels, Vector2I size, int tilt)
    {
        Vector2 middle = (Vector2)size / 2;
        int reach = (int)Math.Ceiling(middle.Length());
        var from = new Vector2I((int)middle.X - reach, (int)middle.Y - reach);
        var within = new Rect2I(from, size - from * 2);
        var shows = new int?[within.Size.X * within.Size.Y];
        foreach ((Vector2I at, Vector2I pixel) in Covered(ColoursOf(pixels), size, tilt))
            shows[(at.Y - from.Y) * within.Size.X + at.X - from.X] = pixel.Y * size.X + pixel.X;
        return (within, shows);
    }

    /// <summary>
    /// Each pixel a turned picture of <paramref name="colours"/> covers, nought being nothing, from where its top-left
    /// corner lies unturned, and the pixel of the picture shown there. It is turned as RotSprite turns pixel art: the
    /// picture is doubled in size again and again, its slanting edges kept smooth, and what then lies under the middle of
    /// each pixel shown is looked up, which frays its lines far less than looking it up in the picture as it is.
    /// </summary>
    /// <param name="colours">The colour of each pixel, row by row, as one number; nought where nothing is seen.</param>
    /// <param name="size">The picture's width and height, in pixels.</param>
    /// <param name="tilt">How far it is turned, in degrees clockwise.</param>
    internal static IEnumerable<(Vector2I At, Vector2I Pixel)> Covered(int[] colours, Vector2I size, int tilt)
    {
        int[] pixels = Finer(colours, size);
        (int width, int height) = (size.X * FinerBy, size.Y * FinerBy);
        Vector2 middle = (Vector2)size / 2;
        int reach = (int)Math.Ceiling(middle.Length());
        float back = -Mathf.DegToRad(tilt);
        for (int y = (int)middle.Y - reach; y < middle.Y + reach; y++)
        {
            for (int x = (int)middle.X - reach; x < middle.X + reach; x++)
            {
                Vector2I under = (Vector2I)(((new Vector2(x + 0.5f, y + 0.5f) - middle).Rotated(back) + middle) * FinerBy).Floor();
                if (under.X < 0 || under.Y < 0 || under.X >= width || under.Y >= height)
                    continue;
                int pixel = pixels[under.Y * width + under.X];
                if (colours[pixel] != 0)
                    yield return (new Vector2I(x, y), new Vector2I(pixel % size.X, pixel / size.X));
            }
        }
    }

    /// <summary>
    /// Which pixel of a picture each place shows once the picture is made <see cref="FinerBy"/> times finer, row by row, its
    /// slanting edges kept smooth: what is looked up in place of the picture as it is turned.
    /// </summary>
    /// <param name="colours">The colour of each pixel, row by row, as one number; nought where nothing is seen.</param>
    /// <param name="size">The picture's width and height, in pixels.</param>
    internal static int[] Finer(int[] colours, Vector2I size)
    {
        int[] pixels = [.. Enumerable.Range(0, colours.Length)];
        (int width, int height) = (size.X, size.Y);
        for (int doubled = 0; doubled < Doublings; doubled++)
            (pixels, width, height) = (Double(pixels, colours, width, height), width * 2, height * 2);
        return pixels;
    }

    /// <summary>
    /// The picture at twice its size (Scale2x), each of its places holding which pixel it shows: a corner of a pixel is
    /// its neighbours' where the two beside that corner are of one colour and the others are not.
    /// </summary>
    /// <param name="pixels">Which pixel of the picture each place shows, row by row.</param>
    /// <param name="colours">The colour of each pixel of the picture.</param>
    /// <param name="width">How many places across it is.</param>
    /// <param name="height">How many places down it is.</param>
    private static int[] Double(int[] pixels, int[] colours, int width, int height)
    {
        var doubled = new int[pixels.Length * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x, own = pixels[at];
                int up = y > 0 ? pixels[at - width] : own, down = y < height - 1 ? pixels[at + width] : own;
                int left = x > 0 ? pixels[at - 1] : own, right = x < width - 1 ? pixels[at + 1] : own;
                bool upLeft = colours[up] == colours[left], upRight = colours[up] == colours[right];
                bool downLeft = colours[down] == colours[left], downRight = colours[down] == colours[right];
                int to = y * 2 * width * 2 + x * 2;
                doubled[to] = upLeft && !downLeft && !upRight ? up : own;
                doubled[to + 1] = upRight && !upLeft && !downRight ? up : own;
                doubled[to + width * 2] = downLeft && !downRight && !upLeft ? down : own;
                doubled[to + width * 2 + 1] = downRight && !upRight && !downLeft ? down : own;
            }
        }

        return doubled;
    }

    /// <summary>The colour of each pixel of <paramref name="data"/>, red, green, blue and alpha a byte each, as one number; nought where nothing is seen.</summary>
    /// <param name="data">The pixels, row by row.</param>
    internal static int[] ColoursOf(byte[] data)
    {
        var colours = new int[data.Length / 4];
        for (int pixel = 0; pixel < colours.Length; pixel++)
            colours[pixel] = data[pixel * 4 + 3] == 0 ? 0 : BitConverter.ToInt32(data, pixel * 4);
        return colours;
    }
}
