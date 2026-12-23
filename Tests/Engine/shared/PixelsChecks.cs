using Engine.Shared;

namespace Engine.Tests.Shared;

/// <summary>Checks of exact distances: their whole and fractional parts and their arithmetic.</summary>
public sealed class PixelsChecks
{
    /// <summary>Twelve whole pixels are twelve and a fraction of 0.</summary>
    [Check]
    public void WholePixelsHaveNoFraction()
    {
        Pixels distance = Pixels.FromWhole(12);
        Expect.Equal(12, distance.Whole);
        Expect.Equal(0, distance.Fraction);
    }

    /// <summary>A quarter of a pixel under 0 is a whole of -1 and a fraction of three quarters, and is negative.</summary>
    [Check]
    public void ANegativeDistanceKeepsANonNegativeFraction()
    {
        Pixels quarter = Pixels.FromParts(0, Pixels.FractionsPerPixel / 4);
        Pixels minusQuarter = -quarter;
        Expect.Equal(-1, minusQuarter.Whole);
        Expect.Equal(Pixels.FractionsPerPixel * 3 / 4, minusQuarter.Fraction);
        Expect.True(minusQuarter.IsNegative);
    }

    /// <summary>Two halves added to three pixels are four exactly.</summary>
    [Check]
    public void FractionsCarryIntoTheWholePixel()
    {
        Pixels half = Pixels.FromParts(0, Pixels.FractionsPerPixel / 2);
        Pixels sum = Pixels.FromWhole(3) + half + half;
        Expect.Equal(Pixels.FromWhole(4), sum);
    }

    /// <summary>A distance under 0 with another added and taken off, both with fractions, is what it was, with nothing lost.</summary>
    [Check]
    public void AddingAndSubtractingTheSameDistanceReturnsToTheStart()
    {
        Pixels start = Pixels.FromParts(-7, 1234);
        Pixels step = Pixels.FromParts(2, 60000);
        Expect.Equal(start, start + step - step);
    }

    /// <summary>A new whole leaves the fraction as it was, and a new fraction the whole.</summary>
    [Check]
    public void TheWholeAndTheFractionCanEachBeReplacedAlone()
    {
        Pixels distance = Pixels.FromParts(5, 100);
        Expect.Equal(Pixels.FromParts(9, 100), distance.WithWhole(9));
        Expect.Equal(Pixels.FromParts(5, Pixels.FractionsPerPixel - 1), distance.WithFraction(Pixels.FractionsPerPixel - 1));
    }

    /// <summary>A whole of -1 with a fraction is still under 0, a fraction over two pixels is more than two, and the size of a distance under 0 is the distance.</summary>
    [Check]
    public void DistancesCompareByTheirTrueSize()
    {
        Expect.True(Pixels.FromParts(-1, 1) < Pixels.Zero);
        Expect.True(Pixels.FromParts(2, 1) > Pixels.FromWhole(2));
        Expect.Equal(Pixels.FromParts(1, 500), (-Pixels.FromParts(1, 500)).Abs());
    }

    /// <summary>A distance made with a fraction of a whole pixel, or one under 0, throws.</summary>
    [Check]
    public void AFractionOutsideOnePixelIsRefused()
    {
        Expect.Throws<ArgumentOutOfRangeException>(() => Pixels.FromParts(0, Pixels.FractionsPerPixel));
        Expect.Throws<ArgumentOutOfRangeException>(() => Pixels.FromParts(0, -1));
    }
}
