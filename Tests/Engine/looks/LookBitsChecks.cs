using Engine.Looks;
using Engine.Tests.World;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Tests.Looks;

/// <summary>
/// Checks of a look's bits (#5311): their colours stepping or blending, what a throw gives of its own in place of its kind's,
/// what they do where they strike the terrain, the line they are gone below, their sway, and drawing out of the room's darkness.
/// </summary>
public sealed class LookBitsChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>Two colours as a kind's data gives them: red, green, blue and how much is drawn, each from 0 to 1.</summary>
    private static readonly List<double> Red = [1, 0, 0, 1], Green = [0, 1, 0, 1];

    /// <summary>A bit whose colours step every ten updates is red for ten and green after, half drawn four updates from its end, and gone as its forty are over.</summary>
    [Check]
    public void ColoursThatStepAreEachHeldTheirUpdatesAndGoOutOverTheLastInQuarterSteps()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var bits = new LookBits(new BitKindData { Palette = [Red, Green], Cooling = 40, Step = 10, Size = 1, Depth = "things" }, world.Room);
        bits.Throw(new Vector2(100, 20), Vector2.Zero, null, 0);
        Expect.Equal(new Color(1, 0, 0, 1), Steps(bits, 9).Colour);
        Expect.Equal(new Color(0, 1, 0, 1), Steps(bits, 1).Colour);
        // Four updates left of its forty: half of it is drawn.
        Expect.Equal(new Color(0, 1, 0, 0.5f), Steps(bits, 26).Colour);
        Steps(bits, 3);
        bits.Step();
        Expect.Equal(0, bits.Shown().Count());
    }

    /// <summary>A bit whose colours do not step is halfway from the first to the last at half its life.</summary>
    [Check]
    public void ColoursLeftToBlendBlendOverItsWholeLife()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var bits = new LookBits(new BitKindData { Palette = [Red, Green], Cooling = 40, Size = 1, Depth = "things" }, world.Room);
        bits.Throw(new Vector2(100, 20), Vector2.Zero, null, 0);
        Expect.Equal(new Color(0.5f, 0.5f, 0, 1), Steps(bits, 20).Colour);
    }

    /// <summary>A bit thrown with its own colour, size, life and wait is not shown or moved for three updates, then lies where it was thrown, blue and three pixels across, and is gone after its five.</summary>
    [Check]
    public void AThrowsOwnColoursSizeLifeAndWaitTakeTheKindsPlace()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var bits = new LookBits(new BitKindData { Palette = [Red], Cooling = 40, Size = 1, Depth = "things", Gravity = 0.1 }, world.Room);
        bits.Throw(new Vector2(100, 20), Vector2.Zero, new BitThrow([new LookColour(0, 0, 1)], 3, 5, 3, null, null), 0);
        // Waiting, it is not drawn, and does not fall.
        for (int update = 0; update < 3; update++)
        {
            Expect.Equal(0, bits.Shown().Count());
            bits.Step();
        }

        var shown = bits.Shown().Single();
        Expect.Equal(new Color(0, 0, 1, 1), shown.Colour);
        Expect.Equal(3, shown.Size);
        Expect.True(shown.Round, "three across, it is a round puff");
        Expect.Equal(new Vector2(99, 19), shown.At);
        Steps(bits, 4);
        bits.Step();
        Expect.Equal(0, bits.Shown().Count());
    }

    /// <summary>A bit falling to the ground lies on its top pixel, is gone, or falls on through it, as its kind says or says nothing.</summary>
    [Check]
    public void WhereItStrikesTheGroundItRestsIsGoneOrPassesAsItsKindSays()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        LookBits Falling(string? strike)
        {
            var bits = new LookBits(new BitKindData { Palette = [Red], Cooling = 200, Size = 1, Depth = "things", Gravity = 0.2, Strike = strike }, world.Room);
            bits.Throw(new Vector2(100, 60), Vector2.Zero, null, 0);
            for (int update = 0; update < 60; update++)
                bits.Step();
            return bits;
        }

        var rested = Falling("rest").Shown().Single();
        Expect.Equal(79f, rested.At.Y);
        Expect.Equal(0, Falling("gone").Shown().Count());
        Expect.True(Falling(null).Shown().Single().At.Y > 96, "one that passes falls on through the ground");
    }

    /// <summary>A bit thrown up is never shown below the liquid's surface, or the line it was thrown from, as its kind says, and is gone when it falls back to it.</summary>
    [Check]
    public void ItIsGoneAsItFallsBackBelowTheRoomsLiquidOrTheLineItWasThrownFrom()
    {
        var world = new StandInWorld(Rows).StartAt(40, 80);
        using (world)
        {
            world.Assets.With("lava.json", """{ "name": "lava" }""");
            world.Place(new Liquid { Name = "Lava", TypeFile = "lava.json", LowSurface = 60, HighSurface = 60 }, 0, 0);
            world.Setup();
            foreach (string below in new[] { "liquid", "thrown" })
            {
                var bits = new LookBits(new BitKindData { Palette = [Red], Cooling = 200, Size = 1, Depth = "things", Gravity = 0.1, Below = below }, world.Room);
                bits.Throw(new Vector2(100, 59), new Vector2(0, -1), null, 0);
                int updates = 0;
                while (bits.Shown().Any())
                {
                    double line = below == "liquid" ? world.Room.Liquid!.Surface.ToNumber() : 60;
                    Expect.True(bits.Shown().Single().At.Y <= Math.Floor(line), $"it is drawn above the line, {below}, at {bits.Shown().Single().At.Y} under {line}");
                    bits.Step();
                    Expect.True(++updates < 100, "it falls back");
                }
            }
        }
    }

    /// <summary>A bit that sways two pixels, begun a quarter through its sway, is shown the whole two to the right.</summary>
    [Check]
    public void ItSwaysToEitherSideFromWhereInItsSwayItBegan()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var bits = new LookBits(new BitKindData { Palette = [Red], Cooling = 200, Size = 1, Depth = "things" }, world.Room);
        bits.Throw(new Vector2(100, 20), Vector2.Zero, new BitThrow(null, null, null, null, 2, null), 0.25f);
        Expect.Equal(new Vector2(102, 20), bits.Shown().Single().At);
    }

    /// <summary>A bit with a tail of two is shown as three pixels in a row back along its way, each a colour on from the one before; standing still it is one.</summary>
    [Check]
    public void ATailIsDrawnBehindItBackAlongItsWayAWholePixelEachAStepOfItsColoursCoolerEach()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        List<double> blue = [0, 0, 1, 1];
        var bits = new LookBits(new BitKindData { Palette = [Red, Green, blue], Cooling = 40, Step = 2, Size = 1, Depth = "things", Tail = 2 }, world.Room);
        bits.Throw(new Vector2(100, 20), new Vector2(2, 0), null, 0);
        bits.Step();
        // A step of its colours every two updates: an update in, it is red, the first pixel behind it two updates on, green,
        // and the second four, blue.
        Expect.Equal("(102, 20) 1 (1, 0, 0, 1) | (101, 20) 1 (0, 1, 0, 1) | (100, 20) 1 (0, 0, 1, 1)",
            string.Join(" | ", bits.Shown().Select(shown => $"{shown.At} {shown.Size} {shown.Colour}")));

        // Still, it has no tail.
        var still = new LookBits(new BitKindData { Palette = [Red, Green, blue], Cooling = 40, Step = 2, Size = 1, Depth = "things", Tail = 2 }, world.Room);
        still.Throw(new Vector2(100, 20), Vector2.Zero, null, 0);
        still.Step();
        Expect.Equal(1, still.Shown().Count());
        bits.Free();
        still.Free();
    }

    /// <summary>A kind with a tail and colours that do not step, with a streak as well, or with a tail of none, throws as its bits are made.</summary>
    [Check]
    public void ATailWantsAStepOfColoursToCoolByAndNoStreakBesideIt()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        foreach (BitKindData kind in new[]
        {
            new BitKindData { Palette = [Red], Cooling = 40, Size = 1, Depth = "things", Tail = 2 },
            new BitKindData { Palette = [Red], Cooling = 40, Step = 2, Size = 1, Depth = "things", Tail = 2, Streak = 1 },
            new BitKindData { Palette = [Red], Cooling = 40, Step = 2, Size = 1, Depth = "things", Tail = 0 },
        })
        {
            Expect.Throws<ArgumentException>(() => new LookBits(kind, world.Room).Free());
        }
    }

    /// <summary>Bits of a kind that says it is not lit have a material no light touches, and those of any other none.</summary>
    [Check]
    public void AKindNotLitIsDrawnOutOfTheRoomsDarkness()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var unlit = new LookBits(new BitKindData { Palette = [Red], Cooling = 10, Size = 1, Depth = "things", Lit = false }, world.Room);
        Expect.True(unlit.Material is CanvasItemMaterial { LightMode: CanvasItemMaterial.LightModeEnum.Unshaded }, "drawn as it is");
        Expect.True(new LookBits(new BitKindData { Palette = [Red], Cooling = 10, Size = 1, Depth = "things" }, world.Room).Material is null, "lit by the room");
        unlit.Free();
    }

    /// <summary>
    /// Of four bits, the one shown with the tag asked for is told by its pixel, colour and how much is drawn, and is gone, once;
    /// those of another tag or none stay, and one of the tag still waiting is thrown in its time.
    /// </summary>
    [Check]
    public void BitsThrownWithATagAreTakenBackWhereTheyLieInTheColourTheyHaveCooledToAndAreGoneAndOneWaitingStays()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        var bits = new LookBits(new BitKindData { Palette = [Red, Green], Cooling = 40, Step = 10, Size = 1, Depth = "things" }, world.Room);
        bits.Throw(new Vector2(100.5f, 20.75f), new Vector2(1, 0.5f), new BitThrow(null, null, null, null, null, "death"), 0);
        bits.Throw(new Vector2(50, 20), Vector2.Zero, new BitThrow(null, null, null, 20, null, "death"), 0);
        bits.Throw(new Vector2(30, 20), Vector2.Zero, new BitThrow(null, null, null, null, null, "other"), 0);
        bits.Throw(new Vector2(20, 20), Vector2.Zero, null, 0);
        for (int update = 0; update < 12; update++)
            bits.Step();
        Expect.Equal(3, bits.Shown().Count());

        // Twelve updates on it lies at 112.5 across and 26.75 down, green and wholly drawn, its second colour's ten updates in.
        var taken = new List<BitTaken>();
        bits.TakeBack("death", taken);
        Expect.Equal(new BitTaken(112, 26, new LookColour(0, 1, 0), 1).ToString(), taken.Single().ToString());
        Expect.Equal(2, bits.Shown().Count());
        taken.Clear();
        bits.TakeBack("death", taken);
        Expect.Equal(0, taken.Count);

        // The one still waiting to be thrown as it was taken back is thrown as it would have been.
        for (int update = 0; update < 10; update++)
            bits.Step();
        Expect.Equal(3, bits.Shown().Count());
        bits.Free();
    }

    /// <summary>Moves <paramref name="bits"/> on <paramref name="updates"/> updates, and answers the one bit as it is shown then.</summary>
    /// <param name="bits">The bits, exactly one of which must be shown after.</param>
    /// <param name="updates">How many updates.</param>
    private static (Vector2 At, int Size, Color Colour, bool Round, Vector2? StreakFrom) Steps(LookBits bits, int updates)
    {
        for (int update = 0; update < updates; update++)
            bits.Step();
        return bits.Shown().Single();
    }
}
