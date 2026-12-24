using Engine.Input;
using Godot;

namespace Engine.Tests.Input;

/// <summary>Checks that a stick is read as one push, a diagonal only near the middle way between two directions (#4747).</summary>
public sealed class StickReadingChecks
{
    /// <summary>The ways the left stick is read as pushed, as bindings write them, "axis:0+" right and "axis:1+" down, in order.</summary>
    /// <param name="reading">How it is read: its deadzone and how wide a diagonal is.</param>
    /// <param name="across">How far right it is, from -1 to 1.</param>
    /// <param name="down">How far down, likewise.</param>
    private static string[] Read(StickReading reading, float across, float down) =>
        [.. reading.Ways(JoyAxis.LeftX, JoyAxis.LeftY, across, down).Order(StringComparer.Ordinal)];

    /// <summary>A push full one way and past the deadzone a little the other is the one way alone.</summary>
    [Check]
    public void FullDownWithALittleAcrossIsDownAlone()
    {
        // The owner's report: full Y with only a tiny bit of X went diagonal.
        Expect.True(Read(StickReading.Standard, 0.25f, 1).SequenceEqual(["axis:1+"]), "full down and a little right is down");
        Expect.True(Read(StickReading.Standard, -1, -0.3f).SequenceEqual(["axis:0-"]), "full left and a little up is left");
    }

    /// <summary>A push between two ways is both; one 30 degrees off is by the standard and not where the diagonal is set narrower, and set to none no push is.</summary>
    [Check]
    public void APushNearTheMiddleWayIsADiagonal()
    {
        Expect.True(Read(StickReading.Standard, 0.7f, -0.7f).SequenceEqual(["axis:0+", "axis:1-"]), "right and up alike is the diagonal");

        // 30 degrees from across: within the standard diagonal's 22.5 to 67.5, outside a diagonal 20 wide (35 to 55).
        float across = MathF.Cos(MathF.PI / 6), down = MathF.Sin(MathF.PI / 6);
        Expect.Equal(2, Read(StickReading.Standard, across, down).Length, "30 degrees is a diagonal by the standard");
        Expect.True(Read(StickReading.Standard with { Diagonal = 20 }, across, down).SequenceEqual(["axis:0+"]), "and across where the diagonal is 20 wide");
        Expect.Equal(1, Read(StickReading.Standard with { Diagonal = 0 }, 0.7f, 0.69f).Length, "a diagonal of none is never two ways");
    }

    /// <summary>A push shorter than the deadzone is no way at all, however high that is set, nor is a stick at rest with none set.</summary>
    [Check]
    public void APushShortOfTheDeadzoneIsNothing()
    {
        Expect.Equal(0, Read(StickReading.Standard, 0.1f, 0.1f).Length, "a push of 0.14 is short of 0.2");
        Expect.Equal(0, Read(StickReading.Standard with { Deadzone = 0 }, 0, 0).Length, "a stick at rest is nothing");
        Expect.True(Read(StickReading.Standard with { Deadzone = 0.5f }, 0.4f, 0).Length == 0, "nor a push short of a deadzone set higher");
    }

    /// <summary>A push is given in 256ths of the stick's reach, no further than all of it, and as nothing short of the deadzone, measured round the middle.</summary>
    [Check]
    public void APushIsGivenInPartsOfTheSticksReach()
    {
        var reading = new StickReading(0.5f, 1);
        Expect.Equal((128, -256), reading.Push(0.5f, -1.2f));
        Expect.Equal((102, 102), reading.Push(0.4f, 0.4f), "neither way alone reaches the deadzone, and both together do");
        Expect.Equal((0, 0), reading.Push(0.3f, 0.3f));
    }

    /// <summary>A way of a stick says which stick it is of, and what is no stick's says none.</summary>
    [Check]
    public void AWayOfAStickIsOfThatStick()
    {
        Expect.Equal("0 0 1 1 none none", string.Join(" ", new[] { "axis:0-", "axis:1+", "axis:2+", "axis:3-", "axis:5+", "pad:1" }.Select(button => StickReading.StickOf(button)?.ToString() ?? "none")));
    }
}
