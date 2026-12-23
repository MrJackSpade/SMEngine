using Godot;

namespace Engine.Ui;

/// <summary>
/// What the HUD draws in an update, in order: pictures, each at its place, filled rectangles, and words. One that is edged
/// has a dark edge about it, so that it reads over a bright room; every edge lies under everything drawn. On the visor what
/// is drawn while <see cref="Glows"/> is set brings its own glow (#5157): a picture its glow map, a rectangle its light about it.
/// Words are written by text nodes the canvas keeps (#5395), over all it draws itself, their dark edge a lettering of its
/// own under all of it.
/// </summary>
public sealed class HudDrawing
{
    /// <summary>
    /// One thing drawn: a picture or, with none, a filled rectangle; how much larger than its own size, in whole times; whether
    /// it is edged; whether it brings its own glow, a picture's from <paramref name="Glow"/>, its glow map for the size it is
    /// drawn at, where it has one; and which of an edged picture's rows show, from one to before another, none for all of them.
    /// </summary>
    /// <param name="Picture">What is drawn, stretched over its area; null for a filled rectangle.</param>
    /// <param name="Area">Where it goes on the HUD, a picture's own edge within it and a rectangle's edge outside it.</param>
    /// <param name="Colour">What a picture is tinted with, white for as it is, or a rectangle filled with.</param>
    /// <param name="Scale">How many of the HUD's pixels each of a picture's is across; for a rectangle, how wide its edge is.</param>
    /// <param name="Edged">Whether it has a dark edge, drawn under everything else.</param>
    /// <param name="Glows">Whether it brings its own glow, drawn behind the whole HUD.</param>
    /// <param name="Glow">A picture's glow map; null for one with none, which then glows not at all, and for a rectangle.</param>
    /// <param name="Rows">Which of an edged picture's rows show, from one to before another; null for all of them.</param>
    /// <param name="Text">The words written there, in place of a picture or a rectangle; null for those.</param>
    internal readonly record struct Drawn(
        Texture2D? Picture, Rect2I Area, Color Colour, int Scale, bool Edged, bool Glows = false, Texture2D? Glow = null, (int From, int To)? Rows = null,
        Written? Text = null);

    /// <summary>
    /// Words written: what they say, the lettering they are in and the lettering of the dark edge under them, whose cells
    /// are a pixel larger all round; and, for a figure turning as a counter's wheel does, what comes into its place and how
    /// many rows of the way it has come.
    /// </summary>
    /// <param name="Words">What is written, or the figure going.</param>
    /// <param name="Lettering">The lettering it is written in.</param>
    /// <param name="Dark">The lettering of its dark edge; null for none.</param>
    /// <param name="Coming">The figure coming, while one turns; null at rest.</param>
    /// <param name="Cut">How many rows the figure coming has risen into the place.</param>
    /// <param name="ComingGlow">The light the figure coming brings; null for none.</param>
    /// <param name="Share">How far a turning figure has turned, from 0 to 1: its light is the one going's less that share, and the one coming's at it.</param>
    internal sealed record Written(string Words, LetterFont Lettering, LetterFont? Dark, string? Coming = null, int Cut = 0, Texture2D? ComingGlow = null, double Share = 0);

    /// <summary>Everything drawn so far, in the order it was, a later thing over an earlier.</summary>
    internal List<Drawn> All { get; } = [];

    /// <summary>The colour of the edge about a rectangle.</summary>
    public Color Edge { get; init; }

    /// <summary>Whether what is drawn from now on brings its own glow on the visor, where the glass gives it none.</summary>
    public bool Glows { get; set; }

    /// <summary>Draws <paramref name="picture"/> with its corner at <paramref name="at"/>, its glow map <paramref name="glow"/>, where it has one, <paramref name="bright"/> times as bright as it is.</summary>
    /// <param name="picture">What is drawn, at its own size and in its own colours, with no edge.</param>
    /// <param name="at">Where on the HUD its top left goes, in the game's pixels.</param>
    /// <param name="glow">The light it brings, used only while <see cref="Glows"/> is set; null for none.</param>
    /// <param name="bright">How many times as bright as it is it is drawn; 1 for as it is.</param>
    public void Picture(Texture2D picture, Vector2I at, Texture2D? glow = null, float bright = 1)
    {
        ArgumentNullException.ThrowIfNull(picture);
        All.Add(new Drawn(picture, new Rect2I(at, (Vector2I)picture.GetSize()), new Color(bright, bright, bright), 1, Edged: false, Glows, glow));
    }

    /// <summary>
    /// Draws a picture that has its own edge, a pixel of it all round: what lies within the edge has its corner at
    /// <paramref name="at"/>. It is drawn <paramref name="scale"/> times its size, in <paramref name="tint"/>, its glow map
    /// <paramref name="glow"/> with it, where it has one.
    /// </summary>
    /// <param name="picture">What is drawn, its outermost pixels all round being its edge.</param>
    /// <param name="at">Where on the HUD what lies within the edge begins, in the game's pixels; the edge lies outside it.</param>
    /// <param name="tint">What the part within the edge is coloured by, white for as it is.</param>
    /// <param name="scale">How many times its size it is drawn, its edge with it; 1 when not given.</param>
    /// <param name="glow">The light it brings, made for that size, used only while <see cref="Glows"/> is set; null for none.</param>
    public void EdgedPicture(Texture2D picture, Vector2I at, Color tint, int scale = 1, Texture2D? glow = null)
    {
        ArgumentNullException.ThrowIfNull(picture);
        All.Add(new Drawn(picture, new Rect2I(at - new Vector2I(scale, scale), (Vector2I)picture.GetSize() * scale), tint, scale, Edged: true, Glows, glow));
    }

    /// <summary>
    /// Draws a figure turning from <paramref name="going"/> to <paramref name="coming"/>, as a counter's wheel turns,
    /// <paramref name="share"/> of the way: two pictures of one size that have their own edge (<see cref="EdgedPicture"/>), the one
    /// going risen out of its place as far as the one coming has risen into it. It brings no glow of its own.
    /// </summary>
    public void Turning(Texture2D going, Texture2D coming, double share, Vector2I at, Color tint, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(going);
        ArgumentNullException.ThrowIfNull(coming);
        int height = going.GetHeight(), within = height - 2, cut = (int)Math.Round(share * within, MidpointRounding.AwayFromZero);
        if (cut <= 0 || cut >= within)
        {
            EdgedPicture(cut >= within ? coming : going, at, tint, scale);
            return;
        }

        Rows(going, -cut, (cut + 1, height));
        Rows(coming, within - cut, (0, cut + 1));

        void Rows(Texture2D picture, int down, (int, int) rows) => All.Add(new Drawn(
            picture, new Rect2I(at + new Vector2I(-1, down - 1) * scale, (Vector2I)picture.GetSize() * scale), tint, scale, Edged: true, Rows: rows));
    }

    /// <summary>
    /// Writes <paramref name="words"/> with the top left of their first cell at <paramref name="at"/>, <paramref name="scale"/>
    /// times their size, in <paramref name="tint"/>; their dark edge in <paramref name="dark"/>, and their glow map
    /// <paramref name="glow"/> with them, where they have one.
    /// </summary>
    /// <param name="words">What is written, on one line.</param>
    /// <param name="lettering">The lettering it is written in.</param>
    /// <param name="at">Where on the HUD the first letter's cell begins, in the game's pixels.</param>
    /// <param name="tint">What the letters are coloured by, white for as the lettering has them.</param>
    /// <param name="scale">How many times their size they are written; 1 when not given.</param>
    /// <param name="dark">The lettering of the dark edge, its cells a pixel larger all round; null for none.</param>
    /// <param name="glow">The light they bring, made for that size, used only while <see cref="Glows"/> is set; null for none.</param>
    public void Words(string words, LetterFont lettering, Vector2I at, Color tint, int scale = 1, LetterFont? dark = null, Texture2D? glow = null)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(lettering);
        All.Add(new Drawn(null, AreaOf(words, lettering, at, scale), tint, scale, dark is not null, Glows, glow, Text: new Written(words, lettering, dark)));
    }

    /// <summary>
    /// Writes a figure turning from <paramref name="going"/> to <paramref name="coming"/>, as a counter's wheel turns,
    /// <paramref name="share"/> of the way: the one going risen out of its place as far as the one coming has risen into
    /// it, both seen only within the place. While <see cref="Glows"/> is set each brings its light as much as it is in the
    /// place: the one going's fading as the one coming's grows.
    /// </summary>
    /// <param name="going">The figure leaving.</param>
    /// <param name="coming">The figure arriving.</param>
    /// <param name="share">How far it has turned, from 0 to 1.</param>
    /// <param name="lettering">The lettering both are written in.</param>
    /// <param name="at">Where on the HUD the figure's cell begins, in the game's pixels.</param>
    /// <param name="tint">What the figures are coloured by.</param>
    /// <param name="scale">How many times their size they are written; 1 when not given.</param>
    /// <param name="dark">The lettering of the dark edge; null for none.</param>
    /// <param name="goingGlow">The light the figure going brings, used only while <see cref="Glows"/> is set; null for none.</param>
    /// <param name="comingGlow">The light the figure coming brings; null for none.</param>
    public void TurningWords(
        string going, string coming, double share, LetterFont lettering, Vector2I at, Color tint, int scale = 1, LetterFont? dark = null,
        Texture2D? goingGlow = null, Texture2D? comingGlow = null)
    {
        ArgumentNullException.ThrowIfNull(going);
        ArgumentNullException.ThrowIfNull(coming);
        ArgumentNullException.ThrowIfNull(lettering);
        int within = lettering.Cell.Y, cut = (int)Math.Round(share * within, MidpointRounding.AwayFromZero);
        if (cut <= 0 || cut >= within)
        {
            Words(cut >= within ? coming : going, lettering, at, tint, scale, dark, cut >= within ? comingGlow : goingGlow);
            return;
        }

        All.Add(new Drawn(
            null, AreaOf(going, lettering, at, scale), tint, scale, dark is not null, Glows, goingGlow,
            Text: new Written(going, lettering, dark, coming, cut, comingGlow, share)));
    }

    /// <summary>The area words take on the HUD: as wide as the lettering lays them and a cell high, times the scale.</summary>
    private static Rect2I AreaOf(string words, LetterFont lettering, Vector2I at, int scale) =>
        new(at, new Vector2I(lettering.WidthOf(words), lettering.Cell.Y) * scale);

    /// <summary>Fills <paramref name="area"/>; <paramref name="edge"/> pixels of edge about it, if any.</summary>
    /// <param name="area">What is filled, on the HUD, in the game's pixels; its edge lies outside it.</param>
    /// <param name="colour">What it is filled with; its edge is in <see cref="Edge"/>.</param>
    /// <param name="edge">How wide the edge is; none when not given.</param>
    public void Fill(Rect2I area, Color colour, int edge = 0) => All.Add(new Drawn(null, area, colour, edge, edge > 0, Glows));
}
