using Engine.Actors.Components;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.Looks;

/// <summary>
/// A picture a thing of the game showed, as a look sees it (#5311): one of an enemy's as it died, fixed as it was then, since
/// the thing is gone by the time a look is told, or one a thing shows as a look asks. A pen draws it as the game showed it (<c>pen:picture_seen</c>), and it says
/// the colour of each of its pixels as shown (<c>pixels</c>), both worked out on the computer from the picture's file, its
/// colours changed as the game changed them, and turned and mirrored as it was, never read from the
/// graphics card.
/// </summary>
[ModKind("seen_picture", ForLooks = true)]
public sealed partial class SeenPicture
{
    /// <summary>The library the picture's file is read through: the room's, which draws with the room's own graphics.</summary>
    private readonly ContentLibrary _content;

    /// <summary>The picture, by its path within the assets tree.</summary>
    private readonly string _picture;

    /// <summary>How the game had changed its colours, in the order the changes were made.</summary>
    private readonly IReadOnlyList<ColourSwap> _swaps;

    /// <summary>Whether it was drawn mirrored left to right.</summary>
    private readonly bool _mirrored;

    /// <summary>How far it was drawn turned about its middle, in degrees clockwise before it was mirrored.</summary>
    private readonly int _tilt;

    /// <summary>The limb of it that was drawn turned, and where its top left lay from its thing's own place then, before it was mirrored; none where it was drawn whole.</summary>
    private readonly (PictureBend Limb, Vector2I Offset)? _bend;

    /// <summary>Where its top left pixel was drawn in the room, and its size, in pixels.</summary>
    private readonly int _x, _y, _width, _height;
    private readonly double _solidity;

    /// <summary>A picture as it was shown.</summary>
    /// <param name="content">The library its file is read through.</param>
    /// <param name="picture">The picture, by its path within the assets tree.</param>
    /// <param name="swaps">How the game had changed its colours.</param>
    /// <param name="mirrored">Whether it was drawn mirrored left to right.</param>
    /// <param name="tilt">How far it was drawn turned about its middle, in degrees clockwise.</param>
    /// <param name="bend">The limb of it that was drawn turned, and where its top left lay from its thing's own place, before it was mirrored; none where it was drawn whole.</param>
    /// <param name="x">How far across the room its left edge was drawn, before any tilt.</param>
    /// <param name="y">How far down the room its top edge was drawn, before any tilt.</param>
    /// <param name="width">How wide it is, in pixels.</param>
    /// <param name="height">How high it is, in pixels.</param>
    /// <param name="solidity">How solid it was shown, from 0, not at all, to 1, wholly.</param>
    private SeenPicture(ContentLibrary content, string picture, IReadOnlyList<ColourSwap> swaps, bool mirrored, int tilt, (PictureBend Limb, Vector2I Offset)? bend, int x, int y, int width, int height, double solidity)
    {
        (_content, _picture, _swaps, _mirrored, _tilt, _bend) = (content, picture, swaps, mirrored, tilt, bend);
        (_x, _y, _width, _height, _solidity) = (x, y, width, height, solidity);
        // Tilted, it is as large as what it lies within then, about the same middle, so mirrored or not it begins as far out.
        if (tilt != 0)
            (_x, _y, _width, _height) = (x + Shown.From.X, y + Shown.From.Y, Shown.Width, Shown.Height);
    }

    /// <summary>
    /// The picture <paramref name="visual"/> shows now, as a look sees it, where it lies in <paramref name="room"/>; none while it
    /// shows none or is not shown. Its place is where its top left pixel is drawn, mirrored as it is.
    /// </summary>
    /// <param name="visual">What shows the picture, in the room.</param>
    /// <param name="room">The room, in whose pixels its place is.</param>
    internal static SeenPicture? Of(ActorVisual visual, World.Room room)
    {
        ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(room);
        if (visual.ShownPicture is not { } texture || visual.Picture.Length == 0 || !visual.IsVisibleInTree())
            return null;
        Vector2 size = texture.GetSize();
        Vector2 corner = room.ToLocal(visual.GlobalPosition) + visual.TurnedMiddle - size / 2;
        // What shows it may be turned too, as a shot to its heading: by whole degrees, and the other way about before it is mirrored.
        int turned = (int)MathF.Round(Mathf.RadToDeg(visual.Rotation)) % 360;
        return new SeenPicture(room.Content, visual.ShownName, visual.ShownSwaps, visual.ShownMirrored, visual.ShownTilt + (visual.ShownMirrored ? -turned : turned),
            visual.ShownBend is { } bend ? (bend, visual.ShownOffset) : null,
            (int)Math.Floor(corner.X), (int)Math.Floor(corner.Y), (int)size.X, (int)size.Y, SolidityOf(visual, room));
    }

    /// <summary>How solid <paramref name="visual"/> is shown in <paramref name="room"/>: its own share, and that of each thing it is held in up to the room, a group drawn as one picture having one of its own.</summary>
    private static double SolidityOf(ActorVisual visual, World.Room room)
    {
        double solid = visual.SelfModulate.A;
        for (Node node = visual; node != room; node = node.GetParent())
        {
            if (node is CanvasItem item)
                solid *= item.Modulate.A * (item is CanvasGroup ? item.SelfModulate.A : 1);
        }

        return solid;
    }

    /// <summary>It as the game showed it: its colours changed, a limb of it turned, and turned and mirrored as it was.</summary>
    internal ContentLibrary.ShownPicture Shown => _content.Shown(_picture, _swaps, _mirrored, _tilt, _bend);

    /// <summary>Where its top left pixel was drawn in the room, and its size: what a pen draws it over.</summary>
    internal Rect2 Place => new(_x, _y, _width, _height);

    /// <summary>The picture, by its path, as <c>enemies/crawler/crawling_1.png</c>.</summary>
    [ForMods]
    private string Picture => _picture;

    /// <summary>How far across the room its left edge was drawn.</summary>
    [ForMods]
    private int X => _x;

    /// <summary>How far down the room its top edge was drawn.</summary>
    [ForMods]
    private int Y => _y;

    /// <summary>How wide it is.</summary>
    [ForMods]
    private int Width => _width;

    /// <summary>How high it is.</summary>
    [ForMods]
    private int Height => _height;

    /// <summary>How solid it was shown, from 0, not at all, to 1, wholly, as those of a boss fading in rise from one to the other.</summary>
    [ForMods]
    internal double Solidity => _solidity;

    /// <summary>Whether it was drawn mirrored left to right.</summary>
    [ForMods]
    private bool Mirrored => _mirrored;

    /// <summary>
    /// Each of its pixels drawn, where it was drawn in the room and its colour as shown, in one list: row by row from its top,
    /// and along each row as its own file has them, from its right where it was drawn mirrored. A pixel is drawn where its file
    /// has it at least half opaque.
    /// </summary>
    /// <returns>The pixels.</returns>
    [ForMods]
    private IReadOnlyList<SeenPixel> Pixels()
    {
        ContentLibrary.ShownPicture shown = Shown;
        var pixels = new List<SeenPixel>();
        for (int v = 0; v < shown.Height; v++)
        {
            for (int u = 0; u < shown.Width; u++)
            {
                int across = _mirrored ? shown.Width - 1 - u : u, at = v * shown.Width + across;
                if (shown.Drawn[at])
                    pixels.Add(new SeenPixel(_x + across, _y + v, LookColour.Of(shown.Colours[at])));
            }
        }

        return pixels;
    }
}
