using Engine.Core;
using Godot;

namespace Engine.Ui;

/// <summary>What the HUD draws on: it shows the pictures and rectangles it is given (<see cref="HudDrawing"/>), and nothing else.</summary>
public partial class HudCanvas : Node2D
{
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
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        foreach (HudDrawing.Drawn drawn in Shown.Where(drawn => drawn.Edged))
            DrawEdge(drawn);
        foreach (HudDrawing.Drawn drawn in Shown)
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

        /// <inheritdoc/>
        public override void _Draw()
        {
            foreach (HudDrawing.Drawn drawn in _canvas.Shown.Where(drawn => drawn.Glows))
            {
                if (drawn.Picture is null)
                {
                    foreach (Vector2I aslant in new Vector2I[] { new(-Reach, -Reach), new(Reach, -Reach), new(-Reach, Reach), new(Reach, Reach) })
                        DrawRect(new Rect2(drawn.Area.Position + aslant, drawn.Area.Size), drawn.Colour * new Color(0.25f, 0.25f, 0.25f));
                }
                else if (drawn.Glow is { } glow)
                {
                    DrawTextureRect(glow, new Rect2(drawn.Area.Position - new Vector2I(Reach, Reach), glow.GetSize()), tile: false, drawn.Colour * new Color(Most, Most, Most));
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
