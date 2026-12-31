using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.World;
using Godot;

namespace Engine.Ui;

/// <summary>
/// An area's map as a plane behind a screen's frame, which the directions move: the pause screen's map page and the
/// map of a saved game are both this. The map's cells show only through the opening of the frame; its markers and
/// labels lie over the frame too. It is first laid so that the middle of what shows of it lies about the middle of
/// the screen and a given place of it (where the player is, or where the game was saved) lies within the page. Its bounds
/// are those of what the area's map shows once it is had, or of what has been explored while it is not, and it can
/// be moved a way only while what shows of it still lies past that edge of the page.
/// </summary>
/// <remarks>
/// Its data gives the size of a "cell" and of the screen ("screen_width", "screen_height"); the "opening" of the
/// frame it shows through ("x", "y", "width", "height", in the frame's own picture); the edges of the part of the
/// screen its bounds are kept to ("left_edge", "right_edge", "top_edge", "bottom_edge"); how it first lies
/// ("centre_column", across which the middle of what shows is put; "centre_line" and "row_middle_above_centre",
/// down; "here_leftmost", "here_rightmost" and "here_top", which the given place must not lie beyond;
/// "lowest_map_top"); the cells its bounds are taken to be while none of it shows ("unrevealed"); and how it is
/// moved, gathering speed and losing it smoothly (#3032): the most pixels an update it moves each way
/// ("scroll_top_speed"), and every how many updates the speed each way changes ("scroll_speed_every").
/// </remarks>
public partial class ScrollingMap : Node2D
{
    /// <summary>The ways the map can be moved: left and right, across, and up and down.</summary>
    public static readonly (string Name, GameAction Action, Vector2I Step)[] Ways =
    [
        ("left", GameAction.MenuLeft, new Vector2I(-1, 0)), ("right", GameAction.MenuRight, new Vector2I(1, 0)),
        ("up", GameAction.MenuUp, new Vector2I(0, -1)), ("down", GameAction.MenuDown, new Vector2I(0, 1)),
    ];

    /// <summary>The two lines the map moves along, each with its two ways: across, and up and down.</summary>
    private static readonly ((string Name, GameAction Action, Vector2I Step) One, (string Name, GameAction Action, Vector2I Step) Other)[] Lines =
        [(Ways[0], Ways[1]), (Ways[2], Ways[3])];

    /// <summary>How it is laid out and moved. It is set, as the views are, by <see cref="Of"/>, and null in a map not made so.</summary>
    private ScrollingMapData? _data;

    /// <summary>The map's cells, drawn within the frame's opening, beneath everything else of it.</summary>
    private MapView? _cells;

    /// <summary>The names written on the map, drawn over its cells.</summary>
    private MapView? _labels;

    /// <summary>The map's markers, of stations and the like, drawn over its labels through the opening of their own.</summary>
    private MapView? _markers;

    /// <summary>The opening the markers and the shower's own signs show through: the frame's opening over again.</summary>
    private Control? _markersOpening;

    /// <summary>What whoever shows the map shows on it, under its markers and over them, laid in the screen's own pixels (<see cref="ShowSign"/>).</summary>
    private Node2D? _signsUnder, _signsOver;

    /// <summary>Where the corner of the map's own plane lies on the screen before the map is moved, in pixels.</summary>
    private Vector2I _plane;

    /// <summary>How many pixels across and down a cell is.</summary>
    private int _cell;

    /// <summary>The frame's opening as its data gives it, on the screen: what <see cref="Widen"/> widens from.</summary>
    private Rect2 _opening;

    /// <summary>The cells the opening reaches past its own either side (<see cref="Widen"/>).</summary>
    private int _widened;

    /// <summary>The rows the opening reaches past its own foot (<see cref="Widen"/>).</summary>
    private int _deepened;

    /// <summary>How far past the standard screen's the edges its bounds are kept to lie, in pixels: either side, and at the foot (<see cref="Fill"/>).</summary>
    private Vector2I _edgesOut;

    /// <summary>The bounds of what shows of the map, in its pixels, which say how far it can be moved; worked out once, as it is made.</summary>
    private Rect2I _bounds;

    /// <summary>How many pixels an update the map is moving each way.</summary>
    private readonly Dictionary<string, int> _speeds = Ways.ToDictionary(way => way.Name, _ => 0, StringComparer.Ordinal);

    /// <summary>The updates of moving played, which say on which the speeds change.</summary>
    private int _updates;

    /// <summary>How far the screen's corner lies from the map's, in pixels: what the map has been moved by.</summary>
    public Vector2I Scroll => new(Mathf.FloorToInt(_at.X), Mathf.FloorToInt(_at.Y));

    /// <summary>
    /// What the map has been moved by, in its pixels, with the part of one it lies past <see cref="Scroll"/>: whole while the
    /// directions alone move it (<see cref="StepScroll"/>) at a zoom of one.
    /// </summary>
    public Vector2 At => _at;

    /// <summary>What <see cref="At"/> gives.</summary>
    private Vector2 _at;

    /// <summary>How many of the screen's pixels one of the map's is, about the middle of the frame's opening (<see cref="Pivot"/>): one until <see cref="Look"/> says otherwise.</summary>
    public float Zoom { get; private set; } = 1;

    /// <summary>The middle of the frame's opening as its data gives it, on the screen, which the map is made larger and smaller about.</summary>
    public Vector2 Pivot => _opening.GetCenter();

    /// <summary>The opening the map shows through as it is now, widened or not (<see cref="Widen"/>), on the screen.</summary>
    public Rect2 Opening => new(MarkersOpening().Position, MarkersOpening().Size);

    /// <summary>The bounds of what shows of the map, in its pixels, from the corner of the first cell to that of the last: what it is moved within.</summary>
    public Rect2I Bounds => _bounds;

    /// <summary>The view that draws its cells, for whoever shows the map to ask what shows of it and to draw over it (<see cref="MapView.OverCells"/>).</summary>
    public MapView CellView => Cells();

    /// <summary>The view that draws its labels, for whoever shows the map to leave some out (<see cref="MapView.HidesLabel"/>).</summary>
    public MapView LabelView => Labels();

    /// <summary>
    /// Has the map lie moved by <paramref name="at"/> and looked at from as near as <paramref name="zoom"/>, both at once and
    /// as they are given: whoever drags, pinches or glides the map says how it moves, and holds it within its ends
    /// (<see cref="EndsAt"/>) or not. It keeps whatever speed the directions have given it (<see cref="StopScrolling"/>).
    /// </summary>
    /// <param name="at">What it is moved by, in the map's pixels, as <see cref="At"/> gives it.</param>
    /// <param name="zoom">How many of the screen's pixels one of the map's is, above none.</param>
    public void Look(Vector2 at, float zoom)
    {
        if (!(zoom > 0 && float.IsFinite(zoom)))
            throw new ArgumentOutOfRangeException(nameof(zoom), zoom, "A map is looked at at a zoom above none.");
        (_at, Zoom) = (at, zoom);
        Place();
    }

    /// <summary>Takes from the map whatever speed the directions have given it, as where something else is about to move it.</summary>
    public void StopScrolling()
    {
        foreach (var way in Ways)
            _speeds[way.Name] = 0;
    }

    /// <summary>
    /// The least and the most the map may be moved by at <paramref name="zoom"/>, across and down: where what shows of it
    /// comes in from each edge of the page. The least is past the most along a line all of it shows on.
    /// </summary>
    /// <param name="zoom">How many of the screen's pixels one of the map's is, above none.</param>
    public (Vector2I Least, Vector2I Most) EndsAt(float zoom)
    {
        ScrollingMapData data = Data();
        Vector2 pivot = Pivot - _plane;
        Vector2 first = pivot + (new Vector2(data.LeftEdge - _edgesOut.X, data.TopEdge) - pivot) / zoom;
        Vector2 last = pivot + (new Vector2(data.RightEdge + _edgesOut.X, data.BottomEdge + _edgesOut.Y) - pivot) / zoom;
        return ((Vector2I)(_bounds.Position - first).Ceil(), (Vector2I)(_bounds.End - last).Floor() + Vector2I.One);
    }

    /// <summary>
    /// A map of <paramref name="area"/> as <paramref name="progress"/> has it, laid out as <paramref name="data"/>
    /// says, first laid about <paramref name="here"/>, a place of the map in its pixels.
    /// </summary>
    /// <param name="data">How it is laid out and moved.</param>
    /// <param name="area">The area whose map it is.</param>
    /// <param name="progress">What is explored and revealed of it.</param>
    /// <param name="content">Where its pictures are loaded from.</param>
    /// <param name="text">The game's words, which its labels are written from.</param>
    /// <param name="frameAt">Where the corner of the frame's picture lies on the screen, which its opening is a part of.</param>
    /// <param name="plane">Where the corner of the map's own plane lies on the screen before it is moved.</param>
    /// <param name="here">The place of the map it is first laid about.</param>
    public static ScrollingMap Of(ScrollingMapData data, Area area, Progress progress, ContentLibrary content, Engine.Shared.GameText text, Vector2I frameAt, Vector2I plane, Vector2I here)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(area);
        int cell = data.Cell;
        if (area.TileSize != cell)
            throw new InvalidOperationException($"The map is laid out for cells of {cell} pixels, and the map of {area.Name} has cells of {area.TileSize}.");
        var map = new ScrollingMap { Name = "Map", _data = data, _cell = cell, _plane = plane };
        OpeningData opening = data.Opening;
        var window = new Control
        {
            Name = "Opening", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(frameAt.X + opening.X, frameAt.Y + opening.Y), Size = new Vector2(opening.Width, opening.Height),
        };
        map.AddChild(window);
        map._opening = new Rect2(window.Position, window.Size);

        // Enough cells to cover the screen wherever the map lies under it, and one more each way for a part cell.
        var cells = new Vector2I(data.ScreenWidth / cell + 1, data.ScreenHeight / cell + 1);
        map._cells = new MapView { Name = "Cells", Window = cells, DrawsLabels = false, DrawsMarkers = false };
        window.AddChild(map._cells);
        map._cells.Present(area, progress, content, text);

        // The signs lie within the opening too: nothing of the map is drawn over its frame. The labels lie over the
        // cells, and the markers over the labels, through an opening of their own, with what whoever shows the map shows
        // on it under them and over them.
        map._labels = new MapView { Name = "Labels", Window = cells, DrawsCells = false, DrawsMarkers = false };
        window.AddChild(map._labels);
        map._labels.Present(area, progress, content, text);
        map._markersOpening = new Control
        {
            Name = "MarkersOpening", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore, Position = window.Position, Size = window.Size,
        };
        map.AddChild(map._markersOpening);
        map._signsUnder = new Node2D { Name = "SignsUnder", Position = -window.Position };
        map._markersOpening.AddChild(map._signsUnder);
        map._markers = new MapView { Name = "Markers", Window = cells, DrawsCells = false, DrawsLabels = false };
        map._markersOpening.AddChild(map._markers);
        map._signsOver = new Node2D { Name = "SignsOver", Position = -window.Position };
        map._markersOpening.AddChild(map._signsOver);
        map._markers.Present(area, progress, content, text);

        map._bounds = BoundsOf(data, area, progress);

        int across = map._bounds.Position.X + map._bounds.Size.X / 2 - data.CentreColumn;
        int hereAcross = here.X - across;
        if (hereAcross > data.HereRightmost)
            across += hereAcross - data.HereRightmost;
        else if (hereAcross <= data.HereLeftmost)
            across -= data.HereLeftmost - hereAcross;
        int middle = map._bounds.Position.Y + map._bounds.Size.Y / 2 + data.RowMiddleAboveCentre;
        int lift = Mathf.FloorToInt((float)(data.CentreLine - middle) / cell) * cell;
        int down = -lift;
        int hereDown = here.Y + lift;
        if (hereDown <= data.HereTop)
            down = Math.Max(down - (data.HereTop - hereDown), -data.LowestMapTop);
        map._at = new Vector2I(across, down);
        map.Place();
        return map;
    }

    /// <summary>
    /// The middle of the bounds of <paramref name="area"/>'s map as <paramref name="progress"/> has it, in its pixels:
    /// where the map of an area the player is not in is first laid about (#3032).
    /// </summary>
    /// <param name="data">The map's layout, for the size of a cell and the cells it is bounded by while nothing of it shows.</param>
    /// <param name="area">The area whose map it is.</param>
    /// <param name="progress">The game's progress: what has been explored, and which maps are had.</param>
    public static Vector2I MiddleOf(ScrollingMapData data, Area area, Progress progress)
    {
        Rect2I bounds = BoundsOf(data, area, progress);
        return bounds.Position + bounds.Size / 2;
    }

    /// <summary>
    /// The bounds of <paramref name="area"/>'s map, in its pixels: of each of its parts (<see cref="Area.Parts"/>), what it
    /// shows once had, or what has been explored of it while it is not; an area's own map is one part.
    /// </summary>
    /// <param name="data">The map's layout, for the size of a cell and the cells it is bounded by while nothing of it shows.</param>
    /// <param name="area">The area, or the whole world joined on one map, whose parts are gone through.</param>
    /// <param name="progress">The game's progress: what has been explored, and which parts' maps are had.</param>
    /// <returns>From the corner of the first cell to the corner of the last: a cell short of them all, across and down.</returns>
    private static Rect2I BoundsOf(ScrollingMapData data, Area area, Progress progress)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(progress);
        int cell = data.Cell;
        // What has been explored counts wherever it is, a place whose cell shows nothing too: every explored place is
        // counted, once: where an area lies on the map in several parts, in the part that has its cell.
        var counted = new List<Vector2I>();
        foreach (AreaPart part in area.Parts)
        {
            bool had = part.RevealedBy.Length > 0 && progress.Has(part.RevealedBy);
            counted.AddRange(had
                ? area.Cells.Where(found => !found.Secret && area.PartAt(found.Place) == part).Select(found => found.Place)
                : progress.Explored.Where(found => found.Area == part.Area && PartOf(new Vector2I(found.Column, found.Row), part.Area) == part).Select(found => new Vector2I(found.Column, found.Row) + part.Offset));
        }
        EdgesData none = data.Unrevealed;
        int left = counted.Count > 0 ? counted.Min(found => found.X) : none.Left;
        int right = counted.Count > 0 ? counted.Max(found => found.X) : none.Right;
        int top = counted.Count > 0 ? counted.Min(found => found.Y) : none.Top;
        int bottom = counted.Count > 0 ? counted.Max(found => found.Y) : none.Bottom;
        return new Rect2I(left * cell, top * cell, (right - left) * cell, (bottom - top) * cell);

        AreaPart PartOf(Vector2I own, string name)
        {
            AreaPart[] parts = [.. area.Parts.Where(part => part.Area == name)];
            return parts.FirstOrDefault(part => own + part.Offset is var place && area.CellAt(place.X, place.Y) is not null && area.PartAt(place) == part) ?? parts[0];
        }
    }

    /// <summary>Whether the map's cells show; without them only the frame's opening is left.</summary>
    public bool ShowsCells
    {
        get => Cells().Visible;
        set => Cells().Visible = value;
    }

    /// <summary>Whether the map's markers and labels show, and the shower's own signs with them.</summary>
    public bool ShowsSigns
    {
        get => Labels().Visible;
        set => (Labels().Visible, MarkersOpening().Visible) = (value, value);
    }

    /// <summary>
    /// Shows <paramref name="sign"/>, something of the shower's own laid in the screen's pixels, on the map: over its cells
    /// and labels, and over its markers or under them, as the saved game's map shows where the game was saved under the
    /// stations. Like them it is seen only within the frame's opening (#5059). One shown on another map is taken from it; it
    /// goes when the map goes.
    /// </summary>
    /// <param name="sign">What is shown, whose own places are in the screen's pixels: it does not move with the map by itself.</param>
    /// <param name="overMarkers">Whether it lies over the map's markers, or between them and its labels.</param>
    public void ShowSign(Node2D sign, bool overMarkers)
    {
        ArgumentNullException.ThrowIfNull(sign);
        sign.GetParent()?.RemoveChild(sign);
        ((overMarkers ? _signsOver : _signsUnder) ?? throw NotMade()).AddChild(sign);
    }

    /// <summary>
    /// Where a place of the map, in its pixels, lies on the screen as the map now lies, at a zoom of one: where a sign on it
    /// (<see cref="ShowSign"/>) is laid, which another zoom moves with the map.
    /// </summary>
    /// <param name="place">The place, from the corner of the map's first cell.</param>
    public Vector2I OnScreen(Vector2I place) => place - Scroll;

    /// <summary>Whether the map can be moved a way: what shows of it still lies past that edge of the page.</summary>
    /// <param name="way">One of <see cref="Ways"/>, by its name; any other throws.</param>
    public bool CanScroll(string way)
    {
        (Vector2I least, Vector2I most) = EndsAt(Zoom);
        return way switch
        {
            "left" => _at.X > least.X,
            "right" => _at.X < most.X,
            "up" => _at.Y > least.Y,
            "down" => _at.Y < most.Y,
            _ => throw new InvalidOperationException($"The map cannot be moved \"{way}\"."),
        };
    }

    /// <summary>
    /// Plays one update of the map's moving, its speed gathered and lost smoothly (#3032), and says whether it came
    /// to an edge with speed to lose there, which sounds. Along each line, across and down, the map first moves by the
    /// speed of each way it can still go, and a way it can no longer go loses its speed; a line it can go neither way
    /// along keeps its speeds. Then, every few updates, along each line the way held, where the map can go that way,
    /// gains a pixel of speed up to the most and the other way loses one, and with neither held both lose one. A
    /// direction held along each line moves it both ways at once, so it moves in eight directions.
    /// </summary>
    /// <param name="input">Which of the menu's directions are held on this update.</param>
    public bool StepScroll(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ScrollingMapData at = Data();
        Dictionary<string, bool> open = Ways.ToDictionary(way => way.Name, way => CanScroll(way.Name), StringComparer.Ordinal);
        bool bumped = false;
        Vector2I moved = Vector2I.Zero;
        foreach (var (one, other) in Lines)
        {
            if (!open[one.Name] && !open[other.Name])
                continue;
            foreach (var way in new[] { one, other })
            {
                if (open[way.Name])
                    moved += way.Step * _speeds[way.Name];
                else if (_speeds[way.Name] > 0)
                    (_speeds[way.Name], bumped) = (0, true);
            }
        }

        if (moved != Vector2I.Zero)
        {
            // The speeds are the screen's, whatever the zoom.
            _at += (Vector2)moved / Zoom;
            Place();
        }

        if (_updates % at.ScrollSpeedEvery == 0)
        {
            foreach (var (one, other) in Lines)
            {
                bool towardOne = input.IsHeld(one.Action) && open[one.Name], towardOther = input.IsHeld(other.Action) && open[other.Name];
                string gains = towardOne == towardOther ? "" : towardOne ? one.Name : other.Name;
                foreach (var way in new[] { one, other })
                {
                    _speeds[way.Name] = way.Name == gains
                        ? Math.Min(_speeds[way.Name] + 1, at.ScrollTopSpeed)
                        : Math.Max(_speeds[way.Name] - 1, 0);
                }
            }
        }

        _updates++;
        return bumped;
    }

    /// <summary>
    /// Has the opening reach <paramref name="cells"/> cells past its own either side, for a display wider than the
    /// standard screen, and <paramref name="rows"/> past its foot: more of the map shows beside it and under it. Only what shows changes: where the map lies, how far it moves
    /// and where it stops are as the standard screen has them.
    /// </summary>
    /// <param name="cells">How many cells more show at each side, none or more; not added to what it was widened by before.</param>
    /// <param name="rows">How many rows more show at the foot, none or more; not added to what it was deepened by before.</param>
    public void Widen(int cells, int rows = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cells);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        if (cells == _widened && rows == _deepened)
            return;
        foreach (Control opening in new[] { Cells().GetParent<Control>(), MarkersOpening() })
        {
            opening.Position = new Vector2(_opening.Position.X - cells * _cell, _opening.Position.Y);
            opening.Size = new Vector2(_opening.Size.X + 2 * cells * _cell, _opening.Size.Y + rows * _cell);
        }

        (_widened, _deepened) = (cells, rows);
        Place();
    }

    /// <summary>
    /// Has the map lie and stop by its opening as it has been widened (<see cref="Widen"/>), not by the standard screen's:
    /// each way, all of it shows where there is room, and otherwise all of it from the end nearer to
    /// <paramref name="here"/>, a place of the map in its pixels, as far as that still shows. At a zoom other than one it
    /// stops so, and is only brought within its ends.
    /// </summary>
    /// <param name="here">The place that stays in view, from the corner of the map's first cell.</param>
    public void Fill(Vector2I here)
    {
        ScrollingMapData at = Data();
        // One row more at the foot than it is deepened by: the standard screen's edge leaves two free there, and one is enough.
        _edgesOut = new Vector2I(_widened, _deepened + 1) * _cell;
        if (Zoom != 1)
        {
            (Vector2I least, Vector2I most) = EndsAt(Zoom);
            _at = new Vector2(Within(_at.X, least.X, most.X), Within(_at.Y, least.Y, most.Y));
            Place();
            return;
        }

        // The edges are where a cell at them no longer lies past them: the last is as far on as one may begin.
        int right = at.RightEdge + _edgesOut.X - _cell, foot = (at.BottomEdge + _edgesOut.Y - 1) / _cell * _cell;
        Vector2I from = OnScreen(_bounds.Position), to = OnScreen(_bounds.End), lies = OnScreen(here / _cell * _cell);
        _at = Scroll - new Vector2I(Come(from.X, to.X, lies.X, at.LeftEdge - _edgesOut.X, right), Come(from.Y, to.Y, lies.Y, at.TopEdge, foot));
        Place();

        // Along a line all of it shows on, the least is past the most, and it lies between them.
        static float Within(float at, int least, int most) => Math.Clamp(at, Math.Min(least, most), Math.Max(least, most));

        static int Come(int from, int to, int here, int first, int last)
        {
            if (to - from <= last - first)
                return Math.Clamp(0, first - from, last - to);
            return Math.Clamp(here - from <= to - here ? first - from : last - to, first - here, last - here);
        }
    }

    /// <summary>Puts the map where it has been moved to.</summary>
    private void Place()
    {
        ScrollingMapData data = Data();
        var first = new Vector2I(Mathf.FloorToInt((float)Scroll.X / _cell), Mathf.FloorToInt((float)Scroll.Y / _cell));
        // A widened opening's cells begin as many cells before the screen's first as it reaches past either side, and those of
        // a map looked at from farther as many more as show then.
        Vector2I before = CellsBeyond() + new Vector2I(_widened, 0);
        Vector2I at = (first - before) * _cell - Scroll + _plane;
        foreach (MapView view in new[] { Cells(), Labels(), Markers() })
        {
            // Each is drawn within an opening, whose corner its own place is measured from.
            Lay(view, at, view.GetParent<Control>());
            view.Window = new Vector2I(data.ScreenWidth / _cell + 1, data.ScreenHeight / _cell + 1) + 2 * before;
            view.Centre = first - before + view.Window / 2;
            view.QueueRedraw();
        }

        // The signs are laid in the screen's own pixels, which the opening's moving does not move.
        foreach (Node2D signs in new[] { _signsUnder ?? throw NotMade(), _signsOver ?? throw NotMade() })
            Lay(signs, Vector2.Zero, MarkersOpening());
    }

    /// <summary>How many cells past those of a zoom of one show each way from farther; none closer.</summary>
    private Vector2I CellsBeyond()
    {
        if (Zoom >= 1)
            return Vector2I.Zero;
        Rect2 opening = Opening;
        Vector2 reach = (Pivot - opening.Position).Max(opening.End - Pivot);
        return (Vector2I)(reach * (1 / Zoom - 1) / _cell).Ceil();
    }

    /// <summary>Lays a part of the map within its opening, at the zoom the map is at.</summary>
    /// <param name="part">What is laid.</param>
    /// <param name="at">Where it lies on the screen at a zoom of one, the map moved by whole pixels.</param>
    /// <param name="opening">The opening it is in.</param>
    private void Lay(Node2D part, Vector2 at, Control opening)
    {
        part.Scale = new Vector2(Zoom, Zoom);
        part.Position = Pivot + (at - (_at - Scroll) - Pivot) * Zoom - opening.Position;
    }

    /// <summary>Has the map show so much beyond what has been explored and revealed: its cells, and the labels and markers that show with them.</summary>
    /// <param name="reveals">How much more it shows, as the tester's assists have it. The bounds it moves within stay as they were.</param>
    public void Reveal(MapReveal reveals)
    {
        foreach (MapView view in new[] { Cells(), Labels(), Markers() })
            view.Reveals = reveals;
    }

    /// <summary>The view of its cells, which a map made by <see cref="Of"/> has.</summary>
    private MapView Cells() => _cells ?? throw NotMade();

    /// <summary>How bright its labels are, one being as they are drawn.</summary>
    public float LabelsLit
    {
        set => Labels().Modulate = new Color(1, 1, 1, value);
    }

    /// <summary>The view of its labels, which a map made by <see cref="Of"/> has.</summary>
    private MapView Labels() => _labels ?? throw NotMade();

    /// <summary>The view of its markers, which a map made by <see cref="Of"/> has.</summary>
    private MapView Markers() => _markers ?? throw NotMade();

    /// <summary>The opening its markers and signs show through, which a map made by <see cref="Of"/> has.</summary>
    private Control MarkersOpening() => _markersOpening ?? throw NotMade();

    /// <summary>How it is laid out and moved, which a map made by <see cref="Of"/> was given.</summary>
    private ScrollingMapData Data() => _data ?? throw NotMade();

    /// <summary>The error thrown by a map that was not made by <see cref="Of"/>, and so has nothing to show.</summary>
    private static InvalidOperationException NotMade() => new("The map has not been made.");
}
