using Engine.Mods;
using Godot;

namespace Engine.Looks;

/// <summary>
/// A picture a look made of its own (#5311), from colours its code worked out on the computer (<c>self:make_picture</c>): a pen
/// draws it as it draws any picture, and its shader reads it as it reads any picture it draws, a texel a pixel. It is written
/// once, as it is made, and goes with the look. A look's shader may read it as data, so many numbers worked out once that it
/// works from.
/// </summary>
[ModKind("look_picture", ForLooks = true)]
public sealed partial class LookPicture
{
    /// <summary>The picture a pen draws as <paramref name="texture"/>.</summary>
    /// <param name="texture">The picture, already written.</param>
    private LookPicture(ImageTexture texture) => Texture = texture;

    /// <summary>What a pen draws it as.</summary>
    internal ImageTexture Texture { get; }

    /// <summary>
    /// A picture <paramref name="width"/> by <paramref name="height"/> pixels of <paramref name="pixels"/>, row by row from its
    /// top, each wholly drawn, each channel held as one of the 256 steps of a picture's.
    /// </summary>
    /// <param name="width">How many pixels across it is.</param>
    /// <param name="height">How many pixels down it is.</param>
    /// <param name="pixels">The colour of each of its pixels.</param>
    /// <exception cref="ArgumentException">It is less than a pixel across or down, a channel is outside 0 to 1, or it is given other than a colour for each of its pixels.</exception>
    internal static LookPicture Of(int width, int height, IReadOnlyList<LookColour> pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width < 1 || height < 1)
            throw new ArgumentException($"A picture is at least a pixel across and down, not {width} by {height}.");
        if (pixels.Count != width * height)
            throw new ArgumentException($"A picture {width} by {height} has {width * height} pixels, and is given {pixels.Count} colours.");
        byte[] data = new byte[width * height * 4];
        for (int at = 0; at < pixels.Count; at++)
        {
            LookColour colour = pixels[at];
            data[at * 4] = Channel(colour.Red, at);
            data[at * 4 + 1] = Channel(colour.Green, at);
            data[at * 4 + 2] = Channel(colour.Blue, at);
            data[at * 4 + 3] = 255;
        }

        return new LookPicture(ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, data)));
    }

    /// <summary>A channel of the colour of the pixel at <paramref name="at"/>, from 0 to 1, as a byte.</summary>
    /// <param name="channel">How much of the channel the colour has; outside 0 to 1 is an error.</param>
    /// <param name="at">The pixel's place among the picture's, the first being 0, for what is said of an error.</param>
    private static byte Channel(double channel, int at) => channel is >= 0 and <= 1
        ? (byte)Math.Round(channel * 255)
        : throw new ArgumentException($"The colour of pixel {at + 1} has a channel of {channel}, and a channel is from 0 to 1.");
}
