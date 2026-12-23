namespace Engine.Shared;

/// <summary>
/// A direction in the room: none pointing right, and growing clockwise as the screen shows it, so that a quarter turn
/// points down. It is counted in 65536ths of a full turn and reckoned in whole numbers only, so that anything aimed
/// by it goes the same way on every machine.
/// </summary>
/// <remarks>
/// A sine here is exact to the nearest part in 2^30, and a distance along a heading to the nearest part of a pixel,
/// a half going away from nothing. Nothing is cut short or counted round, as a game matching an older machine's own
/// arithmetic would have it: such a game keeps that arithmetic itself.
/// </remarks>
public readonly record struct Heading
{
    /// <summary>How many steps make a full turn.</summary>
    public const int PerTurn = 65536;

    private const int Quarter = PerTurn / 4;

    /// <summary>What a whole sine is counted as.</summary>
    private const long Whole = 1L << 30;

    /// <summary>The sine of each step of the first quarter turn and of the quarter turn itself, a whole one counted as <see cref="Whole"/>.</summary>
    private static readonly long[] QuarterSines = [.. Enumerable.Range(0, Quarter + 1).Select(QuarterSine)];

    private readonly ushort _steps;

    private Heading(int steps) => _steps = (ushort)(((steps % PerTurn) + PerTurn) % PerTurn);

    /// <summary>Rightward.</summary>
    public static Heading Right => default;

    /// <summary>Downward.</summary>
    public static Heading Down => new(Quarter);

    /// <summary>Leftward.</summary>
    public static Heading Left => new(2 * Quarter);

    /// <summary>Upward.</summary>
    public static Heading Up => new(3 * Quarter);

    /// <summary>How far round from rightward it points, clockwise, in steps: 0 through one short of a full turn.</summary>
    public int Steps => _steps;

    /// <summary>The heading <paramref name="steps"/> steps clockwise of rightward; more than a turn, or fewer than none, comes round.</summary>
    public static Heading FromSteps(int steps) => new(steps);

    /// <summary>
    /// The heading <paramref name="parts"/> of <paramref name="of"/> equal parts of a turn clockwise of rightward, to the
    /// nearest step: 45 of 360 points down and right.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="of"/> is not positive.</exception>
    public static Heading FromTurn(int parts, int of)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(of);
        long within = (((long)parts % of) + of) % of;
        return new((int)((within * PerTurn * 2 + of) / (2L * of) % PerTurn));
    }

    /// <summary>The heading of one of the eight ways.</summary>
    public static Heading Of(Compass way) => new((int)way * (PerTurn / 8));

    /// <summary>
    /// The heading <paramref name="offset"/> points along, to the nearest step. No distance at all points nowhere, and is
    /// answered as rightward.
    /// </summary>
    public static Heading Of(PixelOffset offset)
    {
        long across = Parts(offset.X), down = Parts(offset.Y);
        if (across == 0 && down == 0)
            return Right;
        long farAcross = Math.Abs(across), farDown = Math.Abs(down);

        // Within the quarter turn from rightward to downward: the last step that is not past the offset, and then the
        // nearer of it and the one after. How far a step is off the offset is the size of what Off gives for it.
        int low = 0, high = Quarter;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Off(middle, farAcross, farDown) >= 0)
                low = middle;
            else
                high = middle - 1;
        }

        if (low < Quarter && -Off(low + 1, farAcross, farDown) < Off(low, farAcross, farDown))
            low++;
        return new((across < 0, down < 0) switch
        {
            (false, false) => low,
            (true, false) => 2 * Quarter - low,
            (true, true) => 2 * Quarter + low,
            (false, true) => PerTurn - low,
        });
    }

    /// <summary>The heading from <paramref name="from"/> toward <paramref name="to"/> (<see cref="Of(PixelOffset)"/>).</summary>
    public static Heading Toward(PixelPosition from, PixelPosition to) => Of(to - from);

    /// <summary>This turned <paramref name="steps"/> steps clockwise; fewer than none turns it the other way.</summary>
    public Heading Turned(int steps) => new(_steps + steps % PerTurn);

    /// <summary>
    /// How many steps clockwise the shorter way round from this to <paramref name="other"/> is; fewer than none is the
    /// other way round. Straight behind is a half turn clockwise.
    /// </summary>
    public int StepsTo(Heading other)
    {
        int clockwise = (other._steps - _steps + PerTurn) % PerTurn;
        return clockwise > PerTurn / 2 ? clockwise - PerTurn : clockwise;
    }

    /// <summary>
    /// This turned toward <paramref name="target"/> the shorter way round, by <paramref name="most"/> steps at most:
    /// <paramref name="target"/> itself where it is no farther off than that.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="most"/> is negative.</exception>
    public Heading TurnedToward(Heading target, int most)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(most);
        int off = StepsTo(target);
        return Math.Abs(off) <= most ? target : Turned(off < 0 ? -most : most);
    }

    /// <summary>A movement of <paramref name="speed"/> an update along this.</summary>
    public PixelVelocity Velocity(Pixels speed) => new(Along(speed, Cosine), Along(speed, Sine));

    /// <summary>The place on a circle of <paramref name="radius"/> this points at, from the circle's middle.</summary>
    public PixelOffset OnCircle(Pixels radius) => OnOval(radius, radius);

    /// <summary>The place on an oval that reaches <paramref name="across"/> to each side and <paramref name="down"/> above and below, at this turn round it, from the oval's middle.</summary>
    public PixelOffset OnOval(Pixels across, Pixels down) => new(Along(across, Cosine), Along(down, Sine));

    /// <summary>The nearest of the eight ways. One midway between two is the one clockwise of it.</summary>
    public Compass NearestOfEight => (Compass)((_steps + PerTurn / 16) / (PerTurn / 8) % 8);

    /// <summary>The nearest of right, down, left and up. One midway between two is the one clockwise of it.</summary>
    public Compass NearestOfFour => (Compass)((_steps + PerTurn / 8) / Quarter % 4 * 2);

    /// <inheritdoc/>
    public override string ToString() => $"{_steps}/{PerTurn} of a turn";

    /// <summary>The sine of this, a whole one counted as <see cref="Whole"/>: how far down it points.</summary>
    private long Sine
    {
        get
        {
            int within = _steps % Quarter;
            return (_steps / Quarter) switch
            {
                0 => QuarterSines[within],
                1 => QuarterSines[Quarter - within],
                2 => -QuarterSines[within],
                _ => -QuarterSines[Quarter - within],
            };
        }
    }

    /// <summary>The cosine of this, counted as <see cref="Sine"/> is: how far right it points.</summary>
    private long Cosine => new Heading(_steps + Quarter).Sine;

    /// <summary>
    /// How far the step <paramref name="step"/> of the first quarter turn is short of pointing along a distance
    /// <paramref name="across"/> right and <paramref name="down"/> below, as the sine of the angle between them times the
    /// distance: below nothing for a step past it.
    /// </summary>
    private static Int128 Off(int step, long across, long down) =>
        (Int128)down * QuarterSines[Quarter - step] - (Int128)across * QuarterSines[step];

    /// <summary><paramref name="size"/> times <paramref name="sine"/>, to the nearest part of a pixel, a half going away from nothing.</summary>
    private static Pixels Along(Pixels size, long sine)
    {
        Int128 product = (Int128)Parts(size) * sine;
        Int128 half = Whole / 2;
        long parts = (long)(product >= 0 ? (product + half) / Whole : -((half - product) / Whole));
        return Pixels.FromParts(checked((int)(parts >> 16)), (int)(parts & (Pixels.FractionsPerPixel - 1)));
    }

    /// <summary>A distance in the parts a pixel is divided into.</summary>
    private static long Parts(Pixels distance) => (long)distance.Whole * Pixels.FractionsPerPixel + distance.Fraction;

    /// <summary>
    /// The sine of a step of the first quarter turn, worked out in exact decimal arithmetic so that every machine fills
    /// the table alike.
    /// </summary>
    private static long QuarterSine(int step)
    {
        if (step == 0)
            return 0;
        if (step == Quarter)
            return Whole;
        decimal x = step * 3.1415926535897932384626433833m / (PerTurn / 2);
        decimal squared = x * x;
        decimal term = x, sum = x;
        for (int k = 1; k < 14; k++)
        {
            term = -term * squared / ((2 * k) * (2 * k + 1));
            sum += term;
        }

        return (long)Math.Round(sum * Whole, MidpointRounding.AwayFromZero);
    }
}
