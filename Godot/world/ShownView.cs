using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// The part of the room on the display: the camera's view and, where the display is wider or taller than the standard
/// screen, as much more of the room about it as the display has room for. The view scrolls by the
/// camera, whose view is the standard screen's size whatever the display's; play reads this only for which enemies take
/// their turns and how far shots go, and only where the game lets it go by the display (<see cref="Core.GameSession.PlayView"/>).
/// One per session.
/// </summary>
/// <remarks>
/// It shows the camera's view in the middle of the display, but for where that would show what lies past the room's
/// edges or past screens closed to the view: there it moves over, as far as the camera's view stays on the display,
/// so as to show the room rather than nothing. Where the open stretch is narrower than the display it stands about the
/// stretch's middle, as far as the camera's view stays on it.
/// It follows the camera exactly; only when what it may show changes (a screen opens or closes, the view comes into a
/// row where the screens are closed differently, a door's passage lets it go) does it glide to where it should now
/// stand, from where it stood. A room just entered is shown at once where it should be.
/// Whoever carries the player steadily may carry the display's top with them (<see cref="CarryTopAt"/>,
/// <see cref="CarryBelowCamera"/>): it then shows the room from there, whatever the room's screens say, until let go.
/// </remarks>
public sealed class ShownView
{
    /// <summary>What says how each screen of the room lets the view in, which the camera goes by too; null before a room is entered.</summary>
    private IScrollCells? _cells;

    /// <summary>How many screens the room is across.</summary>
    private int _columns = 1;

    /// <summary>How many screens the room is down.</summary>
    private int _rows = 1;

    /// <summary>The shift whoever moves the display itself holds it at (<see cref="Hold"/>); null while it goes by the room and the camera.</summary>
    private Vector2I? _held;

    /// <summary>Whether the room is a framed shot, its view always in the display's middle.</summary>
    private bool _viewOnly;

    /// <summary>What the game says of how the room is shown; the plain answers where it says nothing.</summary>
    private IShownRules _rules = Plain;

    /// <summary>The rules of a room with nothing to say.</summary>
    private static readonly IShownRules Plain = new NoRules();

    private sealed class NoRules : IShownRules;

    /// <summary>Whether it has been placed since it was last told of a room or of a new size, and may glide.</summary>
    private bool _placed;

    /// <summary>The room's point at the standard screen's corner as it was last shown.</summary>
    private Vector2I _lastCorner;

    /// <summary>The stretch it might show each way when it last followed: across, then down.</summary>
    private (Stretch Across, Stretch Down) _lastStretches;

    /// <summary>Whether it was let go after being held, and is to glide from where it was held.</summary>
    private bool _letGo;

    /// <summary>How far it still stands from where it should, each way, as it glides there.</summary>
    private Vector2I _glide;

    /// <summary>
    /// The part of the room it may show one way, from one pixel to just short of another; whether it reaches the room's
    /// own edge at its start and at its end: past an edge there is nothing of the room to show or to hide; whether
    /// a closed screen with priority lies just before its start or just after its end, in the lines the display shows;
    /// and whether the display stands with its start at the stretch's, as down in a screen shown from its top.
    /// </summary>
    /// <param name="Start">Its first pixel, across or down the room.</param>
    /// <param name="End">The pixel just past its last.</param>
    /// <param name="AtRoomStart">Whether it reaches the room's left edge, or its top.</param>
    /// <param name="AtRoomEnd">Whether it reaches the room's right edge, or its bottom.</param>
    /// <param name="PriorityBefore">Whether a closed screen with priority lies just before it.</param>
    /// <param name="PriorityAfter">Whether a closed screen with priority lies just after it.</param>
    /// <param name="AgainstStart">Whether the display's start stands at its own, whatever else would have it elsewhere.</param>
    private readonly record struct Stretch(int Start, int End, bool AtRoomStart, bool AtRoomEnd, bool PriorityBefore = false, bool PriorityAfter = false, bool AgainstStart = false)
    {
        /// <summary>How many pixels of the room it holds.</summary>
        public int Length => End - Start;
    }

    /// <summary>A view for a display <paramref name="standard"/> in size, as the camera's view is, until it is told another.</summary>
    /// <param name="standard">The size of the standard screen, in the game's pixels, above zero each way.</param>
    public ShownView(Vector2I standard)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(standard.X);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(standard.Y);
        Standard = standard;
        Size = standard;
        CheckedAcrossIn = standard.X / 2;
    }

    /// <summary>The width and height of one screen of a room, in pixels: the camera's (<see cref="Camera.Screen"/>).</summary>
    public int Screen { get; init; } = Camera.PlainScreen;

    /// <summary>How far in from the view's left edge the camera takes the screen that decides its way down (<see cref="Camera.CheckedAcrossIn"/>).</summary>
    public int CheckedAcrossIn { get; init; }

    private int ScreenOf(int pixel) => Camera.ScreenOf(pixel, Screen);

    /// <summary>The size of the standard screen, which the camera's view and every screen of the game is laid out on.</summary>
    public Vector2I Standard { get; }

    /// <summary>The size of the display, in the game's pixels: at least the standard screen's each way.</summary>
    public Vector2I Size { get; private set; }

    /// <summary>
    /// How far in from the display's corner the standard screen lies, which stands in the display's middle: the
    /// display's corner lies this far above and left of the standard screen's.
    /// </summary>
    public Vector2I Margin => (Size - Standard) / 2;

    /// <summary>
    /// How many pixels a shift moves the display toward where it should stand in an update, each way: what a glide
    /// covers.
    /// </summary>
    public int GlideStep { get; init; } = 4;

    /// <summary>
    /// How far, each way, the room is shown moved from where the camera alone puts it: the room's point at the standard
    /// screen's corner is the camera's corner and this. None when the camera's view is in the display's middle.
    /// </summary>
    public Vector2I Shift { get; private set; }

    /// <summary>The room's point that lies at the standard screen's top-left corner.</summary>
    /// <param name="camera">The camera of play, where it stands now.</param>
    public Vector2I CornerOf(Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector2I corner = new Vector2I(camera.Left, camera.Top) + Shift;
        return CarriedTop(camera) is { } top ? corner with { Y = top } : corner + new Vector2I(0, _carryLeft);
    }

    /// <summary>
    /// The room's point drawn at the standard screen's top-left corner where things are shown finely: the corner
    /// (<see cref="CornerOf"/>) and the part of a pixel the camera stands at, so that a room scrolling slowly moves as
    /// smoothly as what is in it. Where the display is carried, its top is where it is carried to, a whole pixel. It is
    /// for drawing the room alone: everything else of the view is in whole pixels, play's view among it.
    /// </summary>
    /// <param name="camera">The camera of play, where it stands now.</param>
    public Vector2 DrawnCornerOf(Camera camera)
    {
        Vector2I corner = CornerOf(camera);
        return new Vector2(
            corner.X + camera.Position.X.ToDisplay() - camera.Left,
            CarriedTop(camera) is null ? corner.Y + camera.Position.Y.ToDisplay() - camera.Top : corner.Y);
    }

    /// <summary>The room's row the standard screen's top is carried at (<see cref="CarryTopAt"/>); null while it is not.</summary>
    private int? _carriedTop;

    /// <summary>How far below the camera's top the standard screen's top is carried (<see cref="CarryBelowCamera"/>); null while it is not.</summary>
    private int? _carriedShift;

    /// <summary>How far below where the camera puts it the standard screen's top still is, gliding back once it is carried no longer.</summary>
    private int _carryLeft;

    /// <summary>
    /// The room's row the standard screen's top is carried at now, kept on the room: carried, the display shows nothing
    /// above the room's top or below its bottom, so one carried out of a room leaves the display behind at the room's
    /// edge, as the camera's view is left. A room shorter than the display is shown about its middle. Null while the
    /// display is not carried.
    /// </summary>
    private int? CarriedTop(Camera camera)
    {
        if ((_carriedTop ?? camera.Top + _carriedShift) is not { } top)
            return null;
        int first = Margin.Y, last = _rows * Screen - Size.Y + Margin.Y;
        return last < first ? (first + last) / 2 : Math.Clamp(top, first, last);
    }

    /// <summary>
    /// Carries the standard screen's top at <paramref name="top"/> in the room, wherever the camera stands and past
    /// screens closed to the view: for whoever moves the player steadily where the camera follows only in fits, as an
    /// elevator's ride does (#5405, #5406). The camera is not moved, and play goes by it as ever. Carried until told
    /// otherwise, let go (<see cref="StopCarrying"/>) or another room is entered.
    /// </summary>
    /// <param name="top">The room's row, in pixels, shown at the standard screen's top.</param>
    public void CarryTopAt(int top) => (_carriedTop, _carriedShift, _carryLeft) = (top, null, 0);

    /// <summary>
    /// Carries the standard screen's top <paramref name="shift"/> below the camera's, whatever the room's screens say
    /// of where it should stand: for whoever brings the display evenly to where the room puts it, where the room would
    /// move it at once (#5405, #5406). Carried until told otherwise, let go (<see cref="StopCarrying"/>) or another
    /// room is entered.
    /// </summary>
    /// <param name="shift">How far down, in pixels (<see cref="Shift"/>); above the camera's top below zero.</param>
    public void CarryBelowCamera(int shift) => (_carriedTop, _carriedShift, _carryLeft) = (null, shift, 0);

    /// <summary>
    /// Lets the standard screen's top go back to where the room and the camera put it (<see cref="CarryTopAt"/>,
    /// <see cref="CarryBelowCamera"/>), gliding there from where it was carried. Nothing where it is not carried.
    /// </summary>
    /// <param name="camera">The camera of play, where it stands now.</param>
    public void StopCarrying(Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (CarriedTop(camera) is not { } top)
            return;
        (_carriedTop, _carriedShift, _carryLeft) = (null, null, top - (camera.Top + Shift.Y));
    }

    /// <summary>The part of the room on the display.</summary>
    /// <param name="camera">The camera of play, where it stands now.</param>
    /// <returns>As large as the display, so past the room's edges where the room does not fill it.</returns>
    public PixelRect RectOf(Camera camera)
    {
        Vector2I corner = CornerOf(camera) - Margin;
        return new PixelRect(corner.X, corner.Y, Size.X, Size.Y);
    }

    /// <summary>Takes up a display of another size, which is shown at once where it should be.</summary>
    /// <param name="size">The display's size now, in the game's pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is smaller than the standard screen one way or the other.</exception>
    public void Resize(Vector2I size)
    {
        if (size.X < Standard.X || size.Y < Standard.Y)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"A display is at least the standard screen, {Standard}, each way.");
        Size = size;
        Shift = Clamp(Shift);
        _placed = false;
    }

    /// <summary>
    /// Takes up a room as the camera does: its screens, and what says how each lets the view in. A room that is
    /// <paramref name="viewOnly"/> is a framed shot: the camera's view is always shown in the display's middle, wherever
    /// the room's edges are; whoever frames it covers what lies beside it. <paramref name="rules"/> is what the game
    /// says of how the room is shown (<see cref="IShownRules"/>), asked as the display is placed; null for a room with
    /// nothing to say.
    /// </summary>
    public void EnterRoom(IScrollCells cells, int columns, int rows, bool viewOnly, IShownRules? rules)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        (_cells, _columns, _rows, _viewOnly, _rules) = (cells, columns, rows, viewOnly, rules ?? Plain);
        _placed = false;
        (_carriedTop, _carriedShift, _carryLeft) = (null, null, 0);
    }

    /// <summary>
    /// Holds the room shown so far from where the camera alone puts it, whatever the room and the camera say, until let
    /// go: for whoever moves the display itself, as a door's passage scrolls it from one room into the next.
    /// </summary>
    /// <param name="shift">How far, each way, in pixels (<see cref="Shift"/>); kept to what leaves the camera's view on the display.</param>
    public void Hold(Vector2I shift)
    {
        _held = Clamp(shift);
        Shift = Clamp(shift);
    }

    /// <summary>Whether whoever moves the display itself holds it now, as a door's passage does.</summary>
    public bool IsHeld => _held is not null;

    /// <summary>Lets the display go back to standing where the room and the camera say, gliding there from where it was held.</summary>
    public void Release()
    {
        _held = null;
        _letGo = true;
    }

    /// <summary>
    /// Places the display for this update, from where the camera stands, showing no more across or down than
    /// <paramref name="reach"/> allows, where there is one: what the camera could show from where the player can get.
    /// </summary>
    /// <param name="camera">The camera of play, moved for this update already.</param>
    /// <param name="reach">How far the camera could show of the room; null to be kept by the room's screens alone.</param>
    public void Follow(Camera camera, ViewReach? reach)
    {
        ArgumentNullException.ThrowIfNull(camera);
        PixelRect view = camera.View;
        var at = new Vector2I(view.Left, view.Top);
        (Stretch across, Stretch down) = Stretches(view, camera.LowerRest, _placed ? RectOf(camera) : Centred(view));
        int top = ScreenOf(view.Top), bottom = ScreenOf(view.Top + view.Height - 1);
        int left = ScreenOf(view.Left), right = ScreenOf(view.Left + view.Width - 1);
        if (reach?.Across(view) is { } reachedAcross)
            across = Within(across, WithShown(reachedAcross, across, top, bottom, across: true), view.Left, view.Left + view.Width);
        if (reach?.Down(view) is { } reachedDown)
            down = Within(down, WithShown(reachedDown, down, left, right, across: false), view.Top, view.Top + view.Height);
        if (_held is { } held)
        {
            Shift = held;
        }
        else if (!_placed)
        {
            (Shift, _glide) = (Clamp(Settled(view, across, down)), Vector2I.Zero);
        }
        else
        {
            Vector2I target = Settled(view, across, down);

            // Let go, it glides from where it was held. Where what it may show has changed it goes on from where it stood,
            // and glides to where it should now stand.
            if (_letGo)
                _glide = Shift - target;
            if (!_letGo && across != _lastStretches.Across)
                _glide = _glide with { X = _lastCorner.X - at.X - target.X };
            if (!_letGo && down != _lastStretches.Down)
                _glide = _glide with { Y = _lastCorner.Y - at.Y - target.Y };
            _glide = new Vector2I(Glide(_glide.X), Glide(_glide.Y));
            Shift = Clamp(target + _glide);
        }

        _carryLeft = Glide(_carryLeft);
        (_lastCorner, _lastStretches, _letGo, _placed) = (at + Shift, (across, down), false, true);
    }

    /// <summary>
    /// The shift that shows the most of the room about a camera's view at <paramref name="view"/>, as a room's first
    /// look would, for a camera whose view may rest <paramref name="lowerRest"/> below a screen's top.
    /// </summary>
    /// <param name="view">The camera's view as it would stand, in the room's pixels.</param>
    /// <param name="lowerRest">How many pixels below a screen's top that camera's view may come to rest.</param>
    public Vector2I ShiftFor(PixelRect view, int lowerRest)
    {
        (Stretch across, Stretch down) = Stretches(view, lowerRest, Centred(view));
        return Clamp(Settled(view, across, down));
    }

    /// <summary>
    /// What the reach allows one way, <paramref name="reached"/>, taken out to every screen shown to the display alone
    /// (<see cref="IShownRules.IsShownToDisplay"/>) that lies in <paramref name="stretch"/>, in the lines from <paramref name="from"/> to
    /// <paramref name="to"/> the view is in: such a screen is shown whatever the reach says, as it is whatever the room's
    /// screens say. Cut by the reach, a room's bottom chamber stood the display about the chamber, and showed
    /// nothing left of the room (#4597).
    /// </summary>
    /// <param name="reached">The first pixel the reach allows and the one just past its last.</param>
    /// <param name="stretch">The stretch the room's screens allow; a screen not wholly in it adds nothing.</param>
    /// <param name="from">The first row the view is in, or its first column where the way is down.</param>
    /// <param name="to">The last such row or column.</param>
    /// <param name="across">Whether the way is across, not down.</param>
    private (int Start, int End) WithShown((int Start, int End) reached, Stretch stretch, int from, int to, bool across)
    {
        (int start, int end) = reached;
        foreach (Vector2I screen in Screens().Where(_rules.IsShownToDisplay))
        {
            (int along, int line) = across ? (screen.X, screen.Y) : (screen.Y, screen.X);
            int screenStart = along * Screen, screenEnd = screenStart + Screen;
            if (line < from || line > to || screenStart < stretch.Start || screenEnd > stretch.End)
                continue;
            (start, end) = (Math.Min(start, screenStart), Math.Max(end, screenEnd));
        }

        return (start, end);
    }

    /// <summary>Every screen of the room, by column and row.</summary>
    private IEnumerable<Vector2I> Screens()
    {
        for (int row = 0; row < _rows; row++)
        {
            for (int column = 0; column < _columns; column++)
                yield return new Vector2I(column, row);
        }
    }

    /// <summary>A stretch kept within what the reach allows, the view always within it; cut by the reach, it no longer reaches the room's edge there.</summary>
    /// <param name="stretch">The stretch the room's screens allow.</param>
    /// <param name="reached">The first pixel the reach allows and the one just past its last.</param>
    /// <param name="viewStart">The camera's view's first pixel, the same way.</param>
    /// <param name="viewEnd">The pixel just past the camera's view's last.</param>
    private static Stretch Within(Stretch stretch, (int Start, int End) reached, int viewStart, int viewEnd)
    {
        int start = Math.Min(Math.Max(stretch.Start, reached.Start), viewStart), end = Math.Max(Math.Min(stretch.End, reached.End), viewEnd);
        return new Stretch(
            start, end, stretch.AtRoomStart && start == stretch.Start, stretch.AtRoomEnd && end == stretch.End,
            stretch.PriorityBefore && start == stretch.Start, stretch.PriorityAfter && end == stretch.End, stretch.AgainstStart && start == stretch.Start);
    }

    /// <summary>
    /// Where it should stand about a camera's view at <paramref name="view"/>: as <see cref="Along"/> says each way.
    /// </summary>
    /// <param name="view">The camera's view, in the room's pixels.</param>
    /// <param name="across">What it may show across.</param>
    /// <param name="down">What it may show down.</param>
    /// <returns>The shift, each way; none in a framed shot.</returns>
    private Vector2I Settled(PixelRect view, Stretch across, Stretch down)
    {
        if (_viewOnly)
            return Vector2I.Zero;
        return new Vector2I(
            Along(view.Left, view.Width, Size.X, Margin.X, across, hidesPastEnd: false, againstEnd: _rules.AgainstRight, againstStart: _rules.AgainstLeft),
            Along(view.Top, view.Height, Size.Y, Margin.Y, down, hidesPastEnd: _rules.HidesBelowViewRest, againstEnd: _rules.AgainstBottom));
    }

    /// <summary>
    /// The stretch it might show across and down about a camera's view at <paramref name="view"/>. Down, it ends with
    /// the last open screen; in a room that hides what lies below the camera's rest, the last of the column the camera
    /// checks as it goes down, and where the camera's own view can
    /// reach in that screen: no lower than <paramref name="lowerRest"/> below its top, or not below its top at all for
    /// one that aligns the view to its top.
    /// </summary>
    /// <param name="view">The camera's view, in the room's pixels.</param>
    /// <param name="lowerRest">How many pixels below a screen's top the camera's view may come to rest.</param>
    /// <param name="shown">The display as it stands or would stand, whose lines a closed screen with priority counts in.</param>
    private (Stretch Across, Stretch Down) Stretches(PixelRect view, int lowerRest, PixelRect shown)
    {
        int top = ScreenOf(view.Top), bottom = ScreenOf(view.Top + view.Height - 1);
        int left = ScreenOf(view.Left), right = ScreenOf(view.Left + view.Width - 1);
        int checkedColumn = Math.Clamp(ScreenOf(view.Left + CheckedAcrossIn), 0, _columns - 1);

        // A closed screen with priority beside a stretch counts in the lines the display shows, not the camera's view.
        int shownTop = ScreenOf(shown.Top), shownBottom = ScreenOf(shown.Bottom - 1);
        int shownLeft = ScreenOf(shown.Left), shownRight = ScreenOf(shown.Right - 1);
        int middleRow = ScreenOf(view.Top + view.Height / 2);
        (int acrossTop, int acrossBottom) = _rules.AcrossFromMiddleRow ? (middleRow, middleRow) : (top, bottom);
        Stretch across = Run(view.Left, view.Left + view.Width, left, right, _columns, column => AnyOpen(column, acrossTop, acrossBottom, across: true),
            last => (last + 1) * Screen, column => AnyPriority(column, shownTop, shownBottom, across: true));
        // In a room that hides what lies below the camera's rest, a screen counts down only in the column the camera
        // itself checks as it goes down: the view goes no lower than that column lets it, whatever the columns beside
        // it under the view let them (#4091).
        Stretch down = Run(view.Top, view.Top + view.Height, top, bottom, _rows,
            row => _rules.HidesBelowViewRest ? IsOpen(checkedColumn, row) : AnyOpen(row, left, right, across: false),
            last => !_rules.HidesBelowViewRest ? (last + 1) * Screen
                : last * Screen + (Cells.Read(checkedColumn, last) == ScreenScroll.OpenAlignedToTop ? 0 : lowerRest) + view.Height,
            row => AnyPriority(row, shownLeft, shownRight, across: false));

        // In a screen shown from its top, while the view rests in it, the display stands from the screen's top.
        int screenTop = top * Screen;
        if (_rules.IsShownFromTop(new Vector2I(checkedColumn, top)) && view.Top <= screenTop + lowerRest)
            down = new Stretch(screenTop, Math.Max(screenTop + Screen, view.Top + view.Height), top == 0, false, AgainstStart: true);
        return (across, down);
    }

    /// <summary>The display as it would stand with the camera's view in its middle.</summary>
    /// <param name="view">The camera's view, in the room's pixels.</param>
    private PixelRect Centred(PixelRect view) => new(view.Left - Margin.X, view.Top - Margin.Y, Size.X, Size.Y);

    /// <summary>
    /// Whether any screen of a column (<paramref name="across"/>) or a row, between two rows or columns, is closed now
    /// and has priority.
    /// </summary>
    /// <param name="line">The column, or the row where the way is down; one outside the room has none.</param>
    /// <param name="from">The first row asked about, or the first column.</param>
    /// <param name="to">The last row asked about, or the last column.</param>
    /// <param name="across">Whether <paramref name="line"/> is a column, for the way across.</param>
    private bool AnyPriority(int line, int from, int to, bool across)
    {
        for (int other = from; other <= to; other++)
        {
            var screen = across ? new Vector2I(line, other) : new Vector2I(other, line);
            if (_rules.HasPriority(screen) && Cells.Read(screen.X, screen.Y) == ScreenScroll.Closed)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the room's screen at <paramref name="column"/> and <paramref name="row"/> lies in the room and is open to
    /// the display: open to the view, and not closed to the display alone; or shown to the display alone.
    /// </summary>
    /// <param name="column">The screen's column, which may lie outside the room.</param>
    /// <param name="row">The screen's row, which may lie outside the room.</param>
    private bool IsOpen(int column, int row) =>
        column >= 0 && row >= 0 && column < _columns && row < _rows
        && (_rules.IsShownToDisplay(new Vector2I(column, row))
            || (Cells.Read(column, row) != ScreenScroll.Closed && !_rules.IsClosedToDisplay(new Vector2I(column, row))));

    /// <summary>What says how each screen of the room entered lets the view in.</summary>
    /// <exception cref="InvalidOperationException">No room has been entered.</exception>
    private IScrollCells Cells => _cells ?? throw new InvalidOperationException("The shown view has been given no room's screens.");

    /// <summary>Whether any of the screens from <paramref name="from"/> to <paramref name="to"/> across the other way at <paramref name="line"/> is open.</summary>
    /// <param name="line">The column, or the row where the way is down.</param>
    /// <param name="from">The first row asked about, or the first column; what lies outside the room is passed over.</param>
    /// <param name="to">The last row asked about, or the last column.</param>
    /// <param name="across">Whether <paramref name="line"/> is a column, for the way across.</param>
    private bool AnyOpen(int line, int from, int to, bool across)
    {
        int last = across ? _rows - 1 : _columns - 1;
        for (int other = Math.Max(from, 0); other <= Math.Min(to, last); other++)
        {
            if (IsOpen(across ? line : other, across ? other : line))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The stretch, one way, that the display may show: the screens the view is in that are open, and each open one
    /// beside them, with the view itself always within it, ending where <paramref name="endOf"/> says of the last of
    /// them. A screen the view is in that is closed (the camera drifting clear of one) adds nothing beyond the view.
    /// </summary>
    private Stretch Run(int viewStart, int viewEnd, int first, int last, int count, Func<int, bool> open, Func<int, int> endOf, Func<int, bool> priority)
    {
        int from = -1, to = -1;
        for (int screen = Math.Max(first, 0); screen <= Math.Min(last, count - 1); screen++)
        {
            if (!open(screen))
                continue;
            from = from < 0 ? screen : from;
            to = screen;
        }

        if (from < 0)
            return new Stretch(viewStart, viewEnd, false, false);
        while (from > 0 && open(from - 1))
            from--;
        while (to < count - 1 && open(to + 1))
            to++;
        return new Stretch(Math.Min(from * Screen, viewStart), Math.Max(endOf(to), viewEnd), from == 0, to == count - 1, priority(from - 1), priority(to + 1));
    }

    /// <summary>
    /// The shift one way. The display stands with the view in its middle, moved to keep within the stretch it may show;
    /// with its start at the stretch's, where the stretch stands it against its start.
    /// In a stretch narrower than the display it stands about the stretch's middle, but against a closed screen with
    /// priority on one side and not the other, so that what it shows of closed screens is the other side's. Where
    /// <paramref name="hidesPastEnd"/>, as down in a room that hides what lies below the camera's rest, what such a stretch
    /// leaves over never goes past its end: it goes past the room's own end where the stretch reaches that and not the
    /// room's start, where there is nothing of the room, and otherwise before the stretch (#4091). Never so far that the
    /// view is off it.
    /// </summary>
    /// <param name="viewStart">The camera's view's first pixel, this way.</param>
    /// <param name="viewLength">How many pixels the camera's view spans.</param>
    /// <param name="shownLength">How many pixels the display spans.</param>
    /// <param name="margin">How far in from the display's edge the standard screen lies (<see cref="Margin"/>).</param>
    /// <param name="stretch">What the display may show.</param>
    /// <param name="hidesPastEnd">Whether what lies past the stretch's end is hidden before what lies before its start.</param>
    /// <param name="againstEnd">Whether a stretch too short that reaches the room's end stands at the display's end.</param>
    /// <param name="againstStart">Whether a stretch too short that reaches the room's start stands at the display's start.</param>
    private static int Along(int viewStart, int viewLength, int shownLength, int margin, Stretch stretch, bool hidesPastEnd, bool againstEnd = false, bool againstStart = false)
    {
        int start = viewStart - margin;
        if (stretch.AgainstStart)
            start = stretch.Start;
        else if (stretch.Length >= shownLength)
            start = Math.Clamp(start, stretch.Start, stretch.End - shownLength);
        else if (hidesPastEnd && stretch.AtRoomEnd && !stretch.AtRoomStart)
            start = stretch.Start;
        else if (hidesPastEnd)
            start = stretch.End - shownLength;
        else if (stretch.PriorityBefore && !stretch.PriorityAfter)
            start = stretch.Start;
        else if (stretch.PriorityAfter && !stretch.PriorityBefore)
            start = stretch.End - shownLength;
        else if (againstEnd && stretch.AtRoomEnd)
            start = stretch.End - shownLength;
        else if (againstStart && stretch.AtRoomStart)
            start = stretch.Start;
        else
            start = stretch.Start - (shownLength - stretch.Length) / 2;
        start = Math.Clamp(start, viewStart + viewLength - shownLength, viewStart);
        return start - viewStart + margin;
    }

    /// <summary>A shift kept to the ones that leave the camera's view on the display.</summary>
    /// <param name="shift">The shift wanted, each way, in pixels.</param>
    private Vector2I Clamp(Vector2I shift) => new(
        Math.Clamp(shift.X, Margin.X - (Size.X - Standard.X), Margin.X),
        Math.Clamp(shift.Y, Margin.Y - (Size.Y - Standard.Y), Margin.Y));

    /// <summary>What is left of a glide after an update's step of it.</summary>
    /// <param name="left">How far it still has to go one way, in pixels, below zero for left or up.</param>
    private int Glide(int left) => left - Math.Clamp(left, -GlideStep, GlideStep);
}
