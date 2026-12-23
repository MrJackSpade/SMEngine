namespace Engine.Actors.Components;

/// <summary>
/// A picture crumbling away: it comes apart a row at a time from the bottom up, each row sliding down through the
/// ones below it and vanishing as it reaches the ground, each a little after the one beneath. It may wait a while
/// before it starts. It only works out which rows show where; an <see cref="ActorVisual"/> shows them.
/// </summary>
public sealed class RowCrumble
{
    /// <summary>The pace a picture crumbles at, and the bands its rows land by.</summary>
    /// <param name="DelayPerRow">How many updates after the row below it each row starts to fall.</param>
    /// <param name="FallPerUpdate">How many rows a falling row drops each update.</param>
    /// <param name="LeadIn">For how many updates before it falls a row already smears down onto the one below.</param>
    /// <param name="BandRows">The rows of one band of the picture: rows land differently from the foot of a band than from the rest of it.</param>
    public sealed record Pace(int DelayPerRow = 2, int FallPerUpdate = 2, int LeadIn = 4, int BandRows = 8);

    private readonly Pace _pace;

    /// <summary>The falls of the picture's rows, the bottom row's first, which is the order they start in.</summary>
    private readonly Fall[] _falls;

    /// <summary>What <see cref="Rows"/> says, changed in place as the rows slide.</summary>
    private readonly int?[] _rows;

    /// <summary>The updates left before it starts to come apart; 0 once it has.</summary>
    private int _wait;

    /// <summary>
    /// A picture of <paramref name="rowCount"/> rows, whole, that starts to crumble after <paramref name="waitUpdates"/>,
    /// at <paramref name="pace"/> or the usual one.
    /// </summary>
    public RowCrumble(int rowCount, int waitUpdates = 0, Pace? pace = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowCount, 2);
        ArgumentOutOfRangeException.ThrowIfNegative(waitUpdates);
        _pace = pace ?? new Pace();
        ArgumentOutOfRangeException.ThrowIfLessThan(_pace.FallPerUpdate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_pace.BandRows, FootRowsLandingNowhere);
        _wait = waitUpdates;
        _falls = new Fall[rowCount];
        _rows = new int?[rowCount];
        for (int row = 0; row < rowCount; row++)
        {
            _falls[row] = new Fall { Row = rowCount - 1 - row, Delay = row * _pace.DelayPerRow };
            _rows[row] = row;
        }
    }

    /// <summary>Which row of the picture shows at each row down from its top; null where nothing is left.</summary>
    public IReadOnlyList<int?> Rows => _rows;

    /// <summary>Whether it has started to come apart.</summary>
    public bool HasStarted => _wait == 0;

    /// <summary>Whether nothing of it is left.</summary>
    public bool IsOver { get; private set; }

    /// <summary>Ends any wait: it comes apart from the next update.</summary>
    public void StartNow() => _wait = 0;

    /// <summary>
    /// Plays one update: the wait runs down, or the picture crumbles, calling <paramref name="rowFallen"/> for each
    /// row that reaches the ground. Returns whether it crumbled this update.
    /// </summary>
    /// <param name="rowFallen">What is done for each row that lands, as leaving dust where it does.</param>
    public bool Step(Action rowFallen)
    {
        ArgumentNullException.ThrowIfNull(rowFallen);
        if (IsOver)
            return false;
        if (_wait > 0 && --_wait > 0)
            return false;
        int last = _falls.Length - 1;
        for (int index = 0; index < _falls.Length; index++)
        {
            Fall fall = _falls[index];
            if (fall.HasFallen)
                continue;
            if (fall.Delay > 0)
            {
                fall.Delay--;
                if (fall.Delay < _pace.LeadIn)
                    Move(fall.Row, leaving: index >= last - 1);
                continue;
            }

            Move(fall.Row, leaving: true);
            int next = fall.Row + _pace.FallPerUpdate;
            if (next < last)
            {
                fall.Row = next;
                continue;
            }

            rowFallen();
            if (index == last)
            {
                IsOver = true;
                return true;
            }

            fall.HasFallen = true;
        }

        return true;
    }

    /// <summary>The first row of a band from which a sliding row lands in the next band: its last two.</summary>
    private int BandRowsLandingInNextBand => _pace.BandRows - FootRowsLandingNowhere;

    /// <summary>How far down a row slides from the last two rows of a band: into the next band's second and third rows.</summary>
    private const int RowsFallenAcrossBand = 3;

    /// <summary>The rows at the picture's foot from which a sliding row lands nowhere.</summary>
    private const int FootRowsLandingNowhere = 2;

    /// <summary>Slides what shows at a row down to where it lands, leaving the row empty or still showing.</summary>
    /// <param name="row">The row it slides from, down from the picture's top.</param>
    /// <param name="leaving">Whether the row is left empty; otherwise what showed there shows in both places.</param>
    private void Move(int row, bool leaving)
    {
        if (LandingOf(row) is int landing)
            _rows[landing] = _rows[row];
        if (leaving)
            _rows[row] = null;
    }

    /// <summary>
    /// Where a sliding row lands, or nowhere: on the row below it, or three rows down from the last two rows of its
    /// band; nowhere from the picture's last two rows, or below the picture. Landing so, the crumbling
    /// leaves nothing of the picture standing; landing always on the row below would leave every other row.
    /// </summary>
    /// <param name="row">The row it slides from, down from the picture's top.</param>
    private int? LandingOf(int row)
    {
        if (row >= _rows.Length - FootRowsLandingNowhere)
            return null;
        int landing = row + (row % _pace.BandRows < BandRowsLandingInNextBand ? 1 : RowsFallenAcrossBand);
        return landing < _rows.Length ? landing : null;
    }

    /// <summary>One row of the picture on its way to the ground.</summary>
    private sealed class Fall
    {
        /// <summary>Where it is now, in rows down from the picture's top.</summary>
        public int Row { get; set; }

        /// <summary>How many updates are left before it starts to fall.</summary>
        public int Delay { get; set; }

        /// <summary>Whether it has reached the ground, and is done with.</summary>
        public bool HasFallen { get; set; }
    }
}
