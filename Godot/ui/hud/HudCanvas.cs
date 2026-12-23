using Engine.Core;
using Godot;

namespace Engine.Ui;

/// <summary>
/// What the HUD draws on: it shows the pictures, rectangles and words it is given (<see cref="HudDrawing"/>), and nothing
/// else. The words are text nodes it keeps and uses again: the letters over all it draws, their dark edges under it.
/// </summary>
public partial class HudCanvas : Node2D
{
    /// <summary>How much of the dark of a lettering's edge shows, as the pictures' edges have it.</summary>
    private const float DarkShare = 0.6f;

    /// <summary>The text nodes of the words' letters, over what it draws, and of their dark edges, under it; null until words are first shown.</summary>
    private Node2D? _letters, _darks;

    /// <summary>The windows kept for words, of the letters and of the dark edges.</summary>
    private readonly List<WordPlace> _letterPlaces = [], _darkPlaces = [];

    /// <summary>A window kept for words, with its text node, and the second one a turning figure needs, made when one first turns there.</summary>
    /// <param name="Window">What the words are seen through, cut to it only while a figure turns.</param>
    /// <param name="First">The words, or the figure going.</param>
    private sealed record WordPlace(Control Window, PixelText First)
    {
        /// <summary>The figure coming; null until a figure first turns there.</summary>
        public PixelText? Second { get; set; }
    }

    /// <summary>What it was last given to show, empty until then.</summary>
    private HudDrawing _drawing = new();

    /// <summary>What draws the glow behind it; null until it is first given something to show.</summary>
    private HudGlow? _glow;

    /// <summary>What of the drawing rests, from which to before which, a look drawing it in the game's place; none while none does.</summary>
    private (int From, int To)? _resting;

    /// <summary>Leaves out of what it shows what the drawing has from one place to before another, or with none shows it all, from this frame.</summary>
    /// <param name="resting">The first of the drawing's things left out and the one after the last, counted from nought; null to leave out none.</param>
    public void Rest((int From, int To)? resting)
    {
        if (_resting == resting)
            return;
        _resting = resting;
        _glow?.QueueRedraw();
        QueueRedraw();
        LayWords();
    }

    /// <summary>What it draws: the drawing it was given, less what rests.</summary>
    internal List<HudDrawing.Drawn> Shown => _resting is { } resting ? Without(resting) : _drawing.All;

    /// <summary>What the drawing holds but for a run of it, in the same order.</summary>
    /// <param name="resting">The first of the run and the one after its last, counted from nought.</param>
    private List<HudDrawing.Drawn> Without((int From, int To) resting) => [.. _drawing.All.Where((_, at) => at < resting.From || at >= resting.To)];

    /// <summary>Shows <paramref name="drawing"/> in place of what it showed, and behind it the glow of what brings its own.</summary>
    /// <param name="drawing">All there is of the HUD in this update; what of the one before rested rests of this one too.</param>
    public void Show(HudDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        _drawing = drawing;
        if (_glow is null)
        {
            _glow = new HudGlow(this) { Name = "Glow", ShowBehindParent = true };
            AddChild(_glow);
        }

        _glow.QueueRedraw();
        QueueRedraw();
        LayWords();
    }

    /// <summary>Gives each of the words shown its text nodes, and hides those kept that none of them uses.</summary>
    private void LayWords()
    {
        int used = 0;
        foreach (HudDrawing.Drawn drawn in Shown)
        {
            if (drawn.Text is not { } text)
                continue;
            if (_letters is null)
            {
                _darks = new Node2D { Name = "Darks", ShowBehindParent = true, Modulate = new Color(1, 1, 1, DarkShare), TextureFilter = TextureFilterEnum.Nearest };
                _letters = new Node2D { Name = "Letters", TextureFilter = TextureFilterEnum.Nearest };
                AddChild(_darks);
                AddChild(_letters);
            }

            if (used == _letterPlaces.Count)
            {
                _letterPlaces.Add(Place(_letters));
                _darkPlaces.Add(Place(_darks!));
            }

            Lay(_letterPlaces[used], drawn, text, text.Lettering, drawn.Colour, edge: 0);
            if (text.Dark is { } dark)
                Lay(_darkPlaces[used], drawn, text, dark, Colors.White, edge: 1);
            else
                _darkPlaces[used].Window.Visible = false;
            used++;
        }

        for (int at = used; at < _letterPlaces.Count; at++)
            (_letterPlaces[at].Window.Visible, _darkPlaces[at].Window.Visible) = (false, false);

        static WordPlace Place(Node2D layer)
        {
            var window = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            var first = new PixelText();
            window.AddChild(first);
            layer.AddChild(window);
            return new WordPlace(window, first);
        }
    }

    /// <summary>
    /// Lays one of the words' text nodes: at rest the words where they are written; turning, the figure going and the one
    /// coming a cell apart, seen through a window as high as the cell and a pixel wider each side, which is what of them the
    /// rows of their pictures showed.
    /// </summary>
    /// <param name="place">The window and its two text nodes.</param>
    /// <param name="drawn">The words as drawn: where, how large.</param>
    /// <param name="text">What they say.</param>
    /// <param name="lettering">The lettering these nodes write in: the words' own, or their dark edge's.</param>
    /// <param name="tint">What they are coloured by.</param>
    /// <param name="edge">How many pixels this lettering's cells reach past the words' own, all round.</param>
    private static void Lay(WordPlace place, HudDrawing.Drawn drawn, HudDrawing.Written text, LetterFont lettering, Color tint, int edge)
    {
        int scale = drawn.Scale, within = text.Lettering.Cell.Y;
        var size = new Vector2(scale, scale);
        (Control window, PixelText first) = (place.Window, place.First);
        window.Visible = true;
        Write(first, lettering, text.Words);
        (first.Scale, first.Modulate) = (size, tint);
        if (text.Coming is not { } coming)
        {
            (window.ClipContents, window.Position) = (false, drawn.Area.Position - new Vector2I(edge, edge) * scale);
            first.Position = Vector2.Zero;
            if (place.Second is { } resting)
                resting.Visible = false;
            return;
        }

        if (place.Second is not { } second)
        {
            place.Second = second = new PixelText();
            window.AddChild(second);
        }

        (window.ClipContents, window.Position) = (true, drawn.Area.Position - new Vector2I(scale, 0));
        window.Size = new Vector2(drawn.Area.Size.X + 2 * scale, within * scale);
        Write(second, lettering, coming);
        (second.Scale, second.Modulate, second.Visible) = (size, tint, true);
        first.Position = new Vector2(1 - edge, -text.Cut - edge) * scale;
        second.Position = new Vector2(1 - edge, within - text.Cut - edge) * scale;
    }

    /// <summary>
    /// Has a kept text node say <paramref name="words"/> in <paramref name="lettering"/>, changing only what differs: a
    /// node is used again for other words in another lettering, which may lack the letters it held, so it is emptied
    /// before its lettering changes.
    /// </summary>
    private static void Write(PixelText node, LetterFont lettering, string words)
    {
        if (node.Font != lettering)
            (node.Text, node.Font) = ("", lettering);
        if (node.Text != words)
            node.Text = words;
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        foreach (HudDrawing.Drawn drawn in Shown.Where(drawn => drawn.Edged && drawn.Text is null))
            DrawEdge(drawn);
        foreach (HudDrawing.Drawn drawn in Shown.Where(drawn => drawn.Text is null))
        {
            if (drawn.Picture is not { } picture)
                DrawRect(drawn.Area, drawn.Colour);
            else if (drawn.Edged)
                DrawRegion(drawn, picture, new Rect2(Vector2.One, picture.GetSize() - 2 * Vector2.One), drawn.Colour);
            else
                DrawTextureRect(picture, drawn.Area, tile: false, drawn.Colour);
        }
    }

    /// <summary>
    /// The glow behind what the HUD draws that brings its own (<see cref="HudDrawing.Glows"/>, #5157), as light added to what
    /// lies under it: a picture's glow map for the size it is drawn at, in the picture's tint, reaching past it; and about a
    /// rectangle the same light as four copies of it lying aslant, the map's way, would give.
    /// </summary>
    private sealed partial class HudGlow : Node2D
    {
        /// <summary>How far a glow reaches past what it is about, in the HUD's pixels, as the glow maps are made; and the light of a rectangle's each copy.</summary>
        private const int Reach = 2;

        /// <summary>How bright the glow is at most, which a glow map holds its light as a share of.</summary>
        private const float Most = 0.6f;

        /// <summary>The glow as light added to what lies under it, tinted, as much of it as shows (<c>STRENGTH</c>).</summary>
        private const string Code = """
            shader_type canvas_item;
            render_mode blend_premul_alpha, unshaded;
            const float STRENGTH = 0.252;
            varying vec4 tint;
            void vertex() { tint = COLOR; }
            void fragment() { COLOR = vec4(texture(TEXTURE, UV).rgb * tint.rgb * STRENGTH, 0.0); }
            """;

        /// <summary>The canvas it glows behind, whose shown things it goes through each time it is drawn.</summary>
        private readonly HudCanvas _canvas;

        /// <summary>The glow of a canvas, drawn with the shader that adds light.</summary>
        /// <param name="canvas">The canvas it is made the child of, what rests of whose drawing glows no more than it shows.</param>
        public HudGlow(HudCanvas canvas)
        {
            _canvas = canvas;
            Material = new ShaderMaterial { Shader = KeptShaders.Of(Code) };
        }

        /// <summary>Draws a glow map about what is drawn, <paramref name="much"/> of its most.</summary>
        private void Light(HudDrawing.Drawn drawn, Texture2D? glow, float much)
        {
            if (glow is null)
                return;

            // A glow map is made about a picture with its edge; words' area leaves their dark edge out.
            int edge = drawn.Text?.Dark is null ? 0 : drawn.Scale;
            float most = Most * much;
            DrawTextureRect(glow, new Rect2(drawn.Area.Position - new Vector2I(Reach + edge, Reach + edge), glow.GetSize()), tile: false, drawn.Colour * new Color(most, most, most));
        }

        /// <inheritdoc/>
        public override void _Draw()
        {
            foreach (HudDrawing.Drawn drawn in _canvas.Shown.Where(drawn => drawn.Glows))
            {
                if (drawn.Picture is null && drawn.Text is null)
                {
                    foreach (Vector2I aslant in new Vector2I[] { new(-Reach, -Reach), new(Reach, -Reach), new(-Reach, Reach), new(Reach, Reach) })
                        DrawRect(new Rect2(drawn.Area.Position + aslant, drawn.Area.Size), drawn.Colour * new Color(0.25f, 0.25f, 0.25f));
                }
                else
                {
                    // A turning figure's two lights are each as bright as the figure is in its place.
                    bool turns = drawn.Text?.Coming is not null;
                    float share = (float)(drawn.Text?.Share ?? 0);
                    Light(drawn, drawn.Glow, turns ? 1 - share : 1);
                    if (turns)
                        Light(drawn, drawn.Text!.ComingGlow, share);
                }
            }
        }
    }

    /// <summary>The edge of one thing: the outermost pixel of a picture's each side, or the edge's colour about a rectangle.</summary>
    /// <param name="drawn">Something drawn that is edged, as many pixels wide an edge as its scale says.</param>
    private void DrawEdge(HudDrawing.Drawn drawn)
    {
        if (drawn.Picture is not { } picture)
        {
            Rect2 about = drawn.Area.Grow(drawn.Scale);
            Rect2 within = drawn.Area;
            DrawRect(new Rect2(about.Position, about.Size.X, drawn.Scale), _drawing.Edge);
            DrawRect(new Rect2(about.Position.X, within.End.Y, about.Size.X, drawn.Scale), _drawing.Edge);
            DrawRect(new Rect2(about.Position.X, within.Position.Y, drawn.Scale, within.Size.Y), _drawing.Edge);
            DrawRect(new Rect2(within.End.X, within.Position.Y, drawn.Scale, within.Size.Y), _drawing.Edge);
            return;
        }

        Vector2 size = picture.GetSize();
        foreach (Rect2 side in new Rect2[] { new(0, 0, size.X, 1), new(0, size.Y - 1, size.X, 1), new(0, 1, 1, size.Y - 2), new(size.X - 1, 1, 1, size.Y - 2) })
            DrawRegion(drawn, picture, side, Colors.White);
    }

    /// <summary>Draws in its place what of <paramref name="region"/> of an edged picture lies in the rows of it that show.</summary>
    private void DrawRegion(HudDrawing.Drawn drawn, Texture2D picture, Rect2 region, Color tint)
    {
        if (drawn.Rows is { } rows)
            region = region.Intersection(new Rect2(0, rows.From, picture.GetWidth(), rows.To - rows.From));
        if (region.HasArea())
            DrawTextureRectRegion(picture, new Rect2(drawn.Area.Position + region.Position * drawn.Scale, region.Size * drawn.Scale), region, tint);
    }
}
