using System.Runtime.CompilerServices;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// Shows an actor: the picture gameplay selects, which way it faces, whether it is flashing or tinted. It only shows.
/// Nothing here advances gameplay, and gameplay never reads anything back from it.
/// </summary>
[Tool]
public partial class ActorVisual : Node2D, Ui.IRecoloured
{
    /// <summary>The colours of its pictures shown as others, made the first time any is asked for.</summary>
    private Ui.Recolouring? _recolouring;

    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<Shared.ColourSwap> swaps) => (_recolouring ??= new Ui.Recolouring(this)).Recolour(source, swaps);

    /// <summary>Whether it is showing changed colours that <paramref name="source"/> asked for.</summary>
    /// <param name="source">The name the change of colours is shown under.</param>
    public bool ShowsColours(string source) => _recolouring?.Shows(source) == true;

    /// <summary>Whether the picture it is showing is at <paramref name="place"/> or in the folder that names.</summary>
    /// <param name="place">A picture's path within the assets tree, or a folder's.</param>
    public bool ShowsPicturesIn(string place) =>
        Picture.Length > 0 && _content is { } content && Ui.Recolouring.LiesIn(content.Named(Picture), place);

    /// <summary>The picture shown before gameplay selects one, as a path within the assets tree; empty for none.</summary>
    [Export(PropertyHint.File)]
    public string Picture { get; set; } = "";

    /// <summary>Where the picture's top-left corner lies from the actor's origin, in whole pixels.</summary>
    [Export]
    public Vector2I PictureOffset
    {
        get => _pictureOffset;
        set
        {
            if (_pictureOffset == value)
                return;
            _pictureOffset = value;
            Redraw();
        }
    }

    /// <summary>What <see cref="PictureOffset"/> says.</summary>
    private Vector2I _pictureOffset;

    /// <summary>
    /// The picture last loaded, and the library it was loaded from: shown again, it is not looked up again, and is drawn
    /// again only if it moved. A visual shows its picture every update, and its every texture was looked up each time (#4439).
    /// </summary>
    private (string Picture, ContentLibrary? From) _loaded = ("", null);

    /// <summary>Where the step of a timeline being shown puts its picture, beyond <see cref="PictureOffset"/>.</summary>
    private Vector2I _stepOffset;

    /// <summary>
    /// How everything it shows is turned about its own origin, where its pictures lie with them: one drawing shown each
    /// way a thing faces, as a door's cap is (#5504). The picture is read turned (<see cref="ContentLibrary.Laid"/>), so
    /// it is lit, glows and is seen by a look as a picture drawn that way is. A thing that turns about as it plays is
    /// mirrored instead (<see cref="Mirror"/>), which reads no other picture.
    /// </summary>
    [Export]
    public PictureTurn Turned
    {
        get => _turned;
        set
        {
            if (_turned == value)
                return;
            _turned = value;
            if (_loaded.From is not null)
                Load();
        }
    }

    /// <summary>What <see cref="Turned"/> says.</summary>
    private PictureTurn _turned;

    /// <summary>How the step of a timeline being shown is turned about its origin, before <see cref="Turned"/>.</summary>
    private PictureTurn _stepTurn;

    /// <summary>How far that step shows what it shows turned about its own middle, in degrees clockwise.</summary>
    private int _stepTilt;

    /// <summary>What <see cref="Lean"/> says.</summary>
    private int _lean;

    /// <summary>How far what it shows is turned about its own middle, in degrees clockwise: its step's tilt and its own lean.</summary>
    private int Tilt => _stepTilt + _lean;

    /// <summary>
    /// How far everything it shows is turned about its own middle, in degrees clockwise, on the game's own pixels, beside what a
    /// timeline's step tilts it: for a thing that is drawn one way and goes another.
    /// </summary>
    public int Lean
    {
        get => _lean;
        set
        {
            if (_lean == value)
                return;
            _lean = value;
            Redraw();
        }
    }

    /// <summary>The pieces the step of a timeline being shown shows together in place of one picture; null for one picture.</summary>
    private IReadOnlyList<TimelinePiece>? _stepPieces;

    /// <summary>
    /// The picture drawn: <see cref="Picture"/> itself, or, where it is turned or shown in pieces, the picture the
    /// library lays of them (<see cref="ContentLibrary.Laid"/>); and where that one's corner lies from where a picture
    /// at this origin, turned, would have its own.
    /// </summary>
    private (string Name, Vector2I At) _drawn = ("", Vector2I.Zero);

    /// <summary>Where pictures are loaded from.</summary>
    private ContentLibrary? _content;

    /// <summary>The loaded picture being shown.</summary>
    private Texture2D? _texture;

    /// <summary>Whether the picture is mirrored left to right.</summary>
    private bool _mirrored;

    /// <summary>Which row of the picture shows at each row down from its top, when it is shown row by row.</summary>
    private IReadOnlyList<int?>? _rows;

    /// <summary>
    /// Whether the pictures it shows are kept by the library for as long as it, never let go of between rooms
    /// (<see cref="ContentLibrary.LoadKeptTexture"/>): the player's own, shown in every room.
    /// </summary>
    public bool KeepsPictures { get; set; }

    /// <summary>
    /// Gives it the library to load its pictures from, and loads the one it shows from there. What it shows, and where,
    /// stays: a visual that goes on from one room to the next, as the player's does through a door, is bound again to the
    /// next room's library with a timeline's step still showing.
    /// </summary>
    /// <param name="content">The library of the room it is in; the editor's own for a scene open there.</param>
    public void Bind(ContentLibrary content)
    {
        _content = content;
        Load();
    }

    /// <summary>Shows the picture at <paramref name="path"/>; empty shows nothing.</summary>
    /// <param name="path">The picture's path within the assets tree.</param>
    public void Show(string path) => ShowAt(path, Vector2I.Zero, PictureTurn.None, tilt: 0, null);

    /// <summary>Shows the picture at <paramref name="path"/> where a timeline's step puts it, <paramref name="stepOffset"/> from its own offset.</summary>
    /// <param name="path">The picture's path within the assets tree; empty for none.</param>
    /// <param name="stepOffset">How far beyond <see cref="PictureOffset"/> it lies, in whole pixels.</param>
    /// <param name="turn">How the step is turned about the visual's origin.</param>
    /// <param name="tilt">How far the step turns what it shows about its own middle, in degrees clockwise.</param>
    /// <param name="pieces">The pieces shown together in place of the one picture; null for the one picture.</param>
    private void ShowAt(string path, Vector2I stepOffset, PictureTurn turn, int tilt, IReadOnlyList<TimelinePiece>? pieces)
    {
        ArgumentNullException.ThrowIfNull(path);
        bool moved = stepOffset != _stepOffset || tilt != _stepTilt;
        bool laidAnew = turn != _stepTurn || !ReferenceEquals(pieces, _stepPieces);
        (Picture, _stepOffset, _stepTurn, _stepTilt, _stepPieces) = (path, stepOffset, turn, tilt, pieces);
        if (laidAnew || path != _loaded.Picture || !ReferenceEquals(_content, _loaded.From))
            Load();
        else if (moved)
            Redraw();
    }

    /// <summary>Loads the picture it shows from its library, with the part of it in front if it has one, and has it drawn again.</summary>
    private void Load()
    {
        _loaded = (Picture, _content);
        bool shows = Picture.Length > 0 && _content is not null;
        if (shows)
        {
            ContentLibrary content = _content!;
            // Shown as it is, a picture is drawn itself; turned or in pieces, the one picture the library lays of them.
            PictureTurn about = About;
            _drawn = about == PictureTurn.None && _stepPieces is null ? (Picture, Vector2I.Zero)
                : content.Laid(_stepPieces is { } pieces
                    ? [.. pieces.Select(piece => new PicturePart(piece.Picture, new Vector2I(piece.At.X, piece.At.Y), piece.Turn,
                        piece.From is { } from ? new Rect2I(from.X, from.Y, from.Width, from.Height) : null))]
                    : [new PicturePart(Picture, Vector2I.Zero, PictureTurn.None, null)], about);
            Func<string, Texture2D> load = KeepsPictures ? content.LoadKeptTexture : content.LoadTexture;
            _texture = load(_drawn.Name);
            _frontTexture = content.FrontOf(_drawn.Name) is { } front ? load(front) : null;
            _emissionTexture = content.MapOf(_drawn.Name, ContentLibrary.EmissionMap) is { } emission ? load(emission) : null;
        }
        else
        {
            (_texture, _frontTexture, _emissionTexture, _drawn) = (null, null, null, ("", Vector2I.Zero));
        }
        if (_frontTexture is not null && _front is null)
        {
            _front = new VisualFront { Name = "Front", Of = this, ZAsRelative = false, ZIndex = World.RoomDepth.TilesInFront - (FrontUnderCaps ? 1 : 0), UseParentMaterial = true };
            AddChild(_front, forceReadableName: false, InternalMode.Back);
        }

        Redraw();
    }

    /// <summary>
    /// The part of its picture that lies in front of the things standing in a room, where the picture has one beside
    /// it: a picture made from the room's blocks, as a station's display or a door's cap is.
    /// </summary>
    private Texture2D? _frontTexture;

    /// <summary>What draws that part at its own depth, made the first time a picture has one.</summary>
    private VisualFront? _front;

    /// <summary>Has the picture drawn again, the part of it in front too.</summary>
    private void Redraw()
    {
        QueueRedraw();
        _front?.QueueRedraw();
    }

    /// <summary>Shows the picture of a timeline's step, where the step puts it.</summary>
    /// <param name="step">The step, whose offset is the timeline's and its own together; one with no picture shows nothing.</param>
    public void Show(TimelineStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        ShowAt(step.Picture, new Vector2I(step.Offset.X, step.Offset.Y), step.Turn, step.Tilt, step.Pieces);
    }

    /// <summary>Mirrors the picture left to right, or not.</summary>
    /// <param name="mirrored">Whether it is shown mirrored, turned about the visual's own origin.</param>
    public void Mirror(bool mirrored)
    {
        _mirrored = mirrored;
        if (_edges is not null)
            _edges.Mirrored = mirrored;
        Redraw();
    }

    /// <summary>
    /// Shows the picture row by row: at each row down from its top, the row of the picture named there, or nothing.
    /// For something that crumbles or falls apart. Null shows the picture whole again.
    /// </summary>
    /// <param name="rows">For each row from the top, the picture's row shown there, or null for nothing there; rows past the list's end show nothing.</param>
    public void ShowRows(IReadOnlyList<int?>? rows)
    {
        _rows = rows;
        Redraw();
    }

    private Color _tint = Colors.White;
    private float _solid = 1;

    /// <summary>Tints the picture; white leaves it as it is.</summary>
    public void Tint(Color colour)
    {
        _tint = colour;
        Modulate = colour with { A = colour.A * _solid };
    }

    /// <summary>
    /// Shows it as solid as <paramref name="level"/>, from not at all (0) to wholly (1), under whatever tints it: what
    /// a fade of it shows on each of its steps (<see cref="VisualFade"/>).
    /// </summary>
    public void ShowSolid(float level)
    {
        _solid = Math.Clamp(level, 0f, 1f);
        Modulate = _tint with { A = _tint.A * _solid };
    }

    /// <summary>Shows or hides the whole visual, as a flash does on alternate updates.</summary>
    /// <param name="shown">True to show it, false to hide it.</param>
    public void SetShown(bool shown) => Visible = shown;

    /// <inheritdoc/>
    public override void _Ready()
    {
        // In the editor a scene shows its real art through the same path the game uses.
#if TOOLS
        if (!Godot.Engine.IsEditorHint() || _content is not null)
            return;
        if (Picture.Length > 0)
            Bind(ContentLibrary.ForEditor);
        else if (Engine.Editor.FirstPicture.Of(this, ContentLibrary.ForEditor) is { } first)
        {
            // Drawn alone: what the scene says it shows is left as it is, or it would be saved so.
            (_texture, _stepOffset) = (first.Content.LoadTexture(first.Picture), first.At);
            Redraw();
        }
#endif
    }

    /// <summary>
    /// Whether the thing gives off its own light now (<see cref="SurfaceEmission"/>): then no other light falls on its
    /// picture, which would only pile onto its glow (the experiment of #3999). So while any of what glows of it says it
    /// does (<see cref="GivesOwnLightBy"/>): a flying enemy's jet flame and its eye each glow by a map of their own.
    /// </summary>
    public bool GivesOwnLight => _givingLight.Count > 0;

    /// <summary>What glows of it and says it gives off light now.</summary>
    private readonly HashSet<object> _givingLight = [];

    /// <summary>
    /// Whether part of its picture glows now (an eye, a flame): the rest is lit by the room's lights but not by that
    /// glow's own (<see cref="World.GlowLight"/>), which stands nearer to it than to anything.
    /// </summary>
    public bool GlowsInPart => _glowingInPart.Count > 0;

    /// <summary>What glows of it over part of its picture now.</summary>
    private readonly HashSet<object> _glowingInPart = [];

    /// <summary>Says whether <paramref name="glow"/>, something that glows of it, glows over part of its picture now.</summary>
    /// <param name="glow">What says so for itself, as a <see cref="SurfaceEmission"/> does each frame.</param>
    /// <param name="glows">Whether it glows over part of the picture now.</param>
    public void GlowsInPartBy(object glow, bool glows)
    {
        ArgumentNullException.ThrowIfNull(glow);
        if (glows)
            _glowingInPart.Add(glow);
        else
            _glowingInPart.Remove(glow);
    }

    /// <summary>Says whether <paramref name="giver"/>, something that glows of it, gives off light now.</summary>
    /// <param name="giver">What says so for itself, as a <see cref="SurfaceEmission"/> does each frame.</param>
    /// <param name="gives">Whether it glows over all of the picture now, so that no other light is to fall on it.</param>
    public void GivesOwnLightBy(object giver, bool gives)
    {
        ArgumentNullException.ThrowIfNull(giver);
        if (gives)
            _givingLight.Add(giver);
        else
            _givingLight.Remove(giver);
    }

    /// <summary>
    /// Whether the part of its picture drawn in front of the room's things lies under the doors' caps there, as the
    /// sparks of a broken cannon set beside a door do.
    /// </summary>
    [Export]
    public bool FrontUnderCaps { get; set; }

    /// <summary>
    /// Whether it is lit as one body with its thing's other pictures wherever it is drawn: drawn in front of the player,
    /// it is still lit all over, not about its outline alone. A great boss's head, arm and foot, drawn over the player,
    /// are lit as its body behind the player is; lit about their outlines, the head showed a flat shade against the
    /// body, flashing grey where the body flashed white. A head drawn in front of the room's things once out of its
    /// hole took none of the player's own light and flashed grey (#4599).
    /// </summary>
    [Export]
    public bool LitAsOneBody { get; set; }

    /// <summary>
    /// Whether its thing throws the light thrown from behind the front (<see cref="World.BehindFront"/>): that light does
    /// not fall on it, as a lamp worn does not light its wearer (<see cref="World.BehindFront.Thrower"/>).
    /// </summary>
    [Export]
    public bool ThrowsLight { get; set; }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (Godot.Engine.IsEditorHint())
            return;
        // The room's lights fall on the picture unless it gives off its own. Drawn in front of the room's things (in
        // front of the player), nearer than every light in the room, it is lit about its outline only, unless it is part
        // of the wall, as a door is (its thing stops light as rock does, BlocksLight): the light falls on
        // its face as on the rock's.
        _partOfWall ??= GetParent()?.GetChildren().OfType<BlocksLight>().Any() == true;
        bool inFront = Depth() >= World.RoomDepth.InFrontOfThings && !_partOfWall.Value && !LitAsOneBody;
        int lit = ThrowsLight ? World.BehindFront.ThrowerLit : World.BehindFront.Lit;
        LightMask = GivesOwnLight || inFront ? 0 : GlowsInPart ? lit & ~World.GlowLight.Mask : lit;
        bool edged = !GivesOwnLight && inFront;
        if (edged && _edges is null)
        {
            _edges = new World.EdgeLight { Name = "Edges", Draws = on => DrawPicture(on, _texture, Transform2D.Identity), RedrawsEveryUpdate = true, Mirrored = _mirrored };
            AddChild(_edges, forceReadableName: false, InternalMode.Back);
        }

        if (_edges is not null)
            _edges.Visible = edged;
    }

    /// <summary>Whether its thing is part of the wall, stopping light as rock does; worked out the first time it is drawn.</summary>
    private bool? _partOfWall;

    /// <summary>The light about its outline, made the first time it is drawn in front of the room's things.</summary>
    private World.EdgeLight? _edges;

    /// <summary>The depth it is drawn at among the room's, its own and those above it that it is drawn relative to.</summary>
    private int Depth()
    {
        int depth = 0;
        for (Node? node = this; node is CanvasItem item; node = node.GetParent())
        {
            depth += item.ZIndex;
            if (!item.ZAsRelative)
                break;
        }

        return depth;
    }

    /// <summary>
    /// A limb of the picture drawn turned about its joint, on the picture's own pixels, as an arm turned to aim between
    /// its pictures' ways is; none where the picture is drawn whole. A picture shown row by row is drawn whole.
    /// </summary>
    public PictureBend? Bend
    {
        get => _bend;
        set
        {
            if (value == _bend)
                return;
            _bend = value;
            Redraw();
        }
    }

    /// <summary>What <see cref="Bend"/> says.</summary>
    private PictureBend? _bend;

    /// <summary>The limb its picture is drawn with turned now (<see cref="Bend"/>); none where it is drawn whole.</summary>
    internal PictureBend? ShownBend => _rows is null ? _bend : null;

    /// <inheritdoc/>
    public override void _Draw() => DrawPicture(this, _texture, Transform2D.Identity);

    /// <summary>Draws the part of its picture that lies in front, for what shows it at that depth.</summary>
    /// <param name="front">What is drawn on: the visual's front, or the light about its outline, which lie where the visual does.</param>
    internal void DrawFront(CanvasItem front) => DrawPicture(front, _frontTexture, Transform2D.Identity);

    /// <summary>The picture it is showing now; none while it shows nothing.</summary>
    internal Texture2D? ShownPicture => _texture;

    /// <summary>The part of the picture it is showing that lies in front, the size of the whole; none where no part does.</summary>
    internal Texture2D? ShownFront => _frontTexture;

    /// <summary>
    /// The colours the picture it shows is drawn in, the most used first (<see cref="ContentLibrary.Palette"/>), worked out from
    /// the picture's file the first time any asks; none where it shows nothing.
    /// </summary>
    internal IReadOnlyList<Color> ShownColours => _texture is not null && _content is { } content && Picture.Length > 0 ? content.Palette(Picture) : [];

    /// <summary>Whether the picture it is showing is mirrored left to right.</summary>
    internal bool ShownMirrored => _mirrored;

    /// <summary>How far the picture it is showing is turned about its own middle, in degrees clockwise before it is mirrored.</summary>
    internal int ShownTilt => Tilt;

    /// <summary>
    /// Where a place in the picture it is showing is shown, from its own origin: turned and mirrored as the picture is.
    /// </summary>
    /// <param name="fromMiddle">The place as the picture is drawn, from the picture's middle, in pixels.</param>
    internal Vector2 ShownPlace(Vector2 fromMiddle)
    {
        Vector2 turned = fromMiddle.Rotated(Mathf.DegToRad(Tilt));
        return ShownMiddle + (_mirrored ? new Vector2(-turned.X, turned.Y) : turned);
    }

    /// <summary>The turn of what it shows about its own origin: its step's, then its own.</summary>
    private PictureTurn About => PictureTurns.Then(_stepTurn, _turned);

    /// <summary>
    /// Where the picture it is showing has its top-left corner from its own origin before it is mirrored: its own
    /// offset and its step's, turned about the origin as the picture is, and from there the corner of the picture drawn.
    /// </summary>
    internal Vector2I ShownOffset => PictureTurns.About(About, new Rect2I(PictureOffset + _stepOffset, Vector2I.Zero)).Position + _drawn.At;

    /// <summary>
    /// The picture it draws, by its path in the tree: <see cref="Picture"/>, or the picture laid of it where it is shown
    /// turned or in pieces, which is what a look that sees it is shown. Empty while it shows nothing.
    /// </summary>
    internal string ShownName => _drawn.Name;

    /// <summary>The middle of the picture it is showing, from its own origin, mirrored as the picture is.</summary>
    internal Vector2 ShownMiddle
    {
        get
        {
            Vector2 size = _texture?.GetSize() ?? Vector2.Zero;
            Vector2I offset = ShownOffset;
            return new Vector2(_mirrored ? -offset.X - size.X / 2 : offset.X + size.X / 2, offset.Y + size.Y / 2);
        }
    }

    /// <summary>The middle of the picture it is showing, from its origin, turned about it as it is turned itself (its rotation).</summary>
    internal Vector2 TurnedMiddle => ShownMiddle.Rotated(Rotation);

    /// <summary>How far what it shows is turned on the screen, in radians clockwise: its picture's tilt, which goes the other way about where it is mirrored, and its own.</summary>
    internal float ShownAngle => Mathf.DegToRad(_mirrored ? -Tilt : Tilt) + Rotation;

    /// <summary>
    /// Draws the picture it is showing on <paramref name="on"/> where it lies, <paramref name="placed"/> being where it
    /// lies on <paramref name="on"/>, for what shows it again (a surface's glow).
    /// </summary>
    /// <param name="on">What is drawn on, which must be drawing itself.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    internal void DrawShownOn(CanvasItem on, Transform2D placed) => DrawPicture(on, _texture, placed);

    /// <summary>Whether its picture has a part drawn in front of the room's things (<see cref="VisualFront"/>).</summary>
    internal bool HasFront => _frontTexture is not null;

    /// <summary>The emission map of its picture now: what of it gives off light of its own; none for a picture without one.</summary>
    internal Texture2D? ShownEmission => _emissionTexture;

    /// <summary>The emission map loaded with the picture being shown; null where it has none, or nothing is shown.</summary>
    private Texture2D? _emissionTexture;

    /// <summary>The map named <paramref name="map"/> of its picture now (<see cref="ContentLibrary.LoadMapOf"/>); none for a picture without one.</summary>
    /// <param name="map">The map's name, as <see cref="ContentLibrary.EmissionMap"/> or "shine".</param>
    internal Texture2D? ShownMap(string map) => map == ContentLibrary.EmissionMap ? _emissionTexture
        : _drawn.Name.Length > 0 && _content is not null ? _content.LoadMapOf(_drawn.Name, map) : null;

    /// <summary>Draws <paramref name="map"/>, a map of its picture, on <paramref name="on"/>, where the picture lies, it lying at <paramref name="placed"/> there.</summary>
    /// <param name="on">What is drawn on, which must be drawing itself.</param>
    /// <param name="map">The map, as <see cref="ShownMap"/> gives it.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    internal void DrawMapOn(CanvasItem on, Texture2D map, Transform2D placed) => DrawPicture(on, map, placed);

    /// <summary>
    /// Draws the part of its picture drawn in front of the room's things on <paramref name="on"/>, where that part lies,
    /// the picture lying at <paramref name="placed"/> there.
    /// </summary>
    /// <param name="on">What is drawn on, which must be drawing itself.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    internal void DrawFrontOn(CanvasItem on, Transform2D placed) => DrawPicture(on, _frontTexture, placed);

    /// <summary>
    /// Draws <paramref name="texture"/>, a picture the size of the one it shows (a mask of some of its pixels), on
    /// <paramref name="on"/> where its picture lies, it lying at <paramref name="placed"/> there, mirrored and row by row
    /// as the picture is.
    /// </summary>
    /// <param name="on">What is drawn on, which must be drawing itself.</param>
    /// <param name="texture">What is drawn in the picture's place.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    internal void DrawOverPicture(CanvasItem on, Texture2D texture, Transform2D placed) => DrawPicture(on, texture, placed);

    /// <summary>The changes of colours its pictures are shown with now, in the order they are looked through; none where it has none.</summary>
    internal IReadOnlyList<ColourSwap> ShownSwaps => _recolouring?.LiveSwaps ?? [];

    /// <summary>The colour <paramref name="pictured"/>, drawn in <paramref name="region"/> of its pictures, is shown as now, its changes of colours applied.</summary>
    /// <param name="pictured">The colour as the picture's file has it.</param>
    /// <param name="region">The region of the picture it lies in, by its map of regions; 0 for a picture without one.</param>
    internal Color ShownAs(Color pictured, int region) => _recolouring?.ShownAs(pictured, region) ?? pictured;

    /// <summary>
    /// The sides of the screen its picture is shown again beyond, so it reaches on into the wide screen (#4296): repeated,
    /// a picture [ABC] shown beyond both being [ABC][ABC][ABC], as stars are (#4518), or turned over against its own edge,
    /// [CBA][ABC][CBA], where <see cref="TurnsOverBeyond"/>. None until it is told.
    /// </summary>
    public SidesBeyond ShownBeyond
    {
        get => _shownBeyond;
        set
        {
            _shownBeyond = value;
            QueueRedraw();
        }
    }

    /// <summary>Whether what it shows beyond the screen is turned over against its edge rather than repeated.</summary>
    public bool TurnsOverBeyond
    {
        get => _turnsOverBeyond;
        set
        {
            _turnsOverBeyond = value;
            QueueRedraw();
        }
    }

    /// <summary>What <see cref="ShownBeyond"/> says.</summary>
    private SidesBeyond _shownBeyond;

    /// <summary>What <see cref="TurnsOverBeyond"/> says.</summary>
    private bool _turnsOverBeyond;

    /// <summary>
    /// Draws one of its picture's textures where the picture lies, <paramref name="placed"/> being where its own place
    /// lies on <paramref name="on"/>, mirrored and row by row as the picture is, and again beyond each side it is shown
    /// beyond, repeated or turned over.
    /// </summary>
    /// <param name="on">What is drawn on, whose own drawing transform is left at <paramref name="placed"/>.</param>
    /// <param name="texture">The picture, its front part or a map of it; null draws nothing.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    private void DrawPicture(CanvasItem on, Texture2D? texture, Transform2D placed)
    {
        if (texture is null)
            return;
        var size = texture.GetSize();
        Vector2I offset = ShownOffset;
        Texture2D? shown = _texture;
        if (ShownBend is { } bend && shown is not null)
        {
            Texture2D? limb = bend.From is { } from && _content is { } content ? content.LoadTexture(from.Picture) : null;
            texture = HeldFor(on, BentPictures.Of(texture, shown, bend, _mirrored, offset, limb));
            shown = BentPictures.Of(shown, shown, bend, _mirrored, offset, limb);
        }

        DrawPictureAt(on, placed, texture, shown, size, offset.X, offset.Y, turnedOver: false);
        // Its own left and right are the screen's, unless it is shown mirrored.
        SidesBeyond beyond = _shownBeyond;
        if (beyond.HasFlag(_mirrored ? SidesBeyond.Right : SidesBeyond.Left))
            DrawPictureAt(on, placed, texture, shown, size, offset.X - size.X, offset.Y, turnedOver: _turnsOverBeyond);
        if (beyond.HasFlag(_mirrored ? SidesBeyond.Left : SidesBeyond.Right))
            DrawPictureAt(on, placed, texture, shown, size, offset.X + size.X, offset.Y, turnedOver: _turnsOverBeyond);
        on.DrawSetTransformMatrix(placed);
    }

    /// <summary>What each thing drawn on was last drawn with that was made for the drawing, and the frame it was drawn in.</summary>
    private static readonly ConditionalWeakTable<CanvasItem, StrongBox<(ulong Frame, List<Resource> Made)>> DrawnWith = new();

    /// <summary>
    /// Keeps <paramref name="made"/> for as long as <paramref name="on"/> shows it, which is until it is drawn again: what is
    /// drawn holds nothing itself, so something let go of everywhere else would vanish from the screen.
    /// </summary>
    /// <param name="on">What is drawn on, which must be drawing itself.</param>
    /// <param name="made">What it is drawn with.</param>
    /// <returns><paramref name="made"/>.</returns>
    private static T HeldFor<T>(CanvasItem on, T made) where T : Resource
    {
        StrongBox<(ulong Frame, List<Resource> Made)> held = DrawnWith.GetOrCreateValue(on);
        // A thing is drawn whole within one frame, so what an earlier frame drew it with is shown no more.
        if (held.Value.Made is null || held.Value.Frame != Godot.Engine.GetProcessFrames())
            held.Value = (Godot.Engine.GetProcessFrames(), []);
        held.Value.Made.Add(made);
        return made;
    }

    /// <summary>What <paramref name="on"/> was last drawn with that was made for the drawing, and is kept while it shows (<see cref="HeldFor"/>).</summary>
    /// <param name="on">What was drawn on.</param>
    internal static IReadOnlyList<Resource> HeldBy(CanvasItem on) => DrawnWith.TryGetValue(on, out var held) ? held.Value.Made : [];

    /// <summary>
    /// Draws <paramref name="texture"/> of <paramref name="size"/> with its left edge at <paramref name="left"/> as the
    /// picture lies before it is mirrored, turned over in itself where <paramref name="turnedOver"/> says, and mirrored
    /// and row by row (then never tilted) as the picture is, or tilted as its step says. Turned over, it is drawn through a turn about its own middle, so where it lies
    /// never hangs on where a rectangle of a width below nought is drawn, which put the turned-over copies beyond a
    /// picture's sides one picture's width off (#4299).
    /// </summary>
    /// <param name="on">What is drawn on.</param>
    /// <param name="placed">Where the visual's origin lies there, and how it is turned.</param>
    /// <param name="texture">What is drawn.</param>
    /// <param name="picture">The picture shown, its limb turned where one is (<see cref="Bend"/>), whose pixels say what a tilt covers.</param>
    /// <param name="size">The texture's width and height, in pixels.</param>
    /// <param name="left">Its left edge from the visual's origin before any mirroring, in pixels.</param>
    /// <param name="top">Its top edge from the visual's origin, in pixels.</param>
    /// <param name="turnedOver">Whether it is turned left to right in itself, besides any mirroring of the visual.</param>
    private void DrawPictureAt(CanvasItem on, Transform2D placed, Texture2D texture, Texture2D? picture, Vector2 size, float left, float top, bool turnedOver)
    {
        if (_mirrored)
            (left, turnedOver) = (-(left + size.X), !turnedOver);
        on.DrawSetTransformMatrix(turnedOver ? placed * new Transform2D(new Vector2(-1, 0), new Vector2(0, 1), new Vector2(2 * left + size.X, 0)) : placed);
        Rect2 Across(float y, float height) => new(left, y, size.X, height);
        if (_rows is { } rows)
        {
            int count = Math.Min(rows.Count, (int)size.Y);
            for (int row = 0; row < count; row++)
            {
                if (rows[row] is { } source)
                    on.DrawTextureRectRegion(texture, Across(top + row, 1), new Rect2(0, source, size.X, 1));
            }

            return;
        }

        if (Tilt != 0 && picture is not null)
            on.DrawMesh(HeldFor(on, TurnedPixels.Of(picture, Tilt)), texture, new Transform2D(0, new Vector2(left, top)));
        else
            on.DrawTextureRect(texture, Across(top, size.Y), tile: false);
    }
}
