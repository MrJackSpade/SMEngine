using Engine.Shared;

namespace Engine.Tests.Shared;

/// <summary>Checks of a heading: where it points, what aims along it, and how it turns.</summary>
public sealed class HeadingChecks
{
    [Check]
    public void TheFourStraightWaysPointWhereTheyAreNamed()
    {
        Pixels speed = Pixels.FromWhole(3);
        Expect.Equal(new PixelVelocity(speed, Pixels.Zero), Heading.Right.Velocity(speed));
        Expect.Equal(new PixelVelocity(Pixels.Zero, speed), Heading.Down.Velocity(speed));
        Expect.Equal(new PixelVelocity(-speed, Pixels.Zero), Heading.Left.Velocity(speed));
        Expect.Equal(new PixelVelocity(Pixels.Zero, -speed), Heading.Up.Velocity(speed));
    }

    [Check]
    public void AHeadingIsTakenFromOnePlaceTowardAnother()
    {
        PixelPosition from = PixelPosition.FromWhole(100, 100);
        Expect.Equal(Heading.Right, Heading.Toward(from, PixelPosition.FromWhole(140, 100)));
        Expect.Equal(Heading.Down, Heading.Toward(from, PixelPosition.FromWhole(100, 101)));
        Expect.Equal(Heading.Left, Heading.Toward(from, PixelPosition.FromWhole(-900, 100)));
        Expect.Equal(Heading.Up, Heading.Toward(from, PixelPosition.FromWhole(100, 0)));
        Expect.Equal(Heading.FromTurn(1, 8), Heading.Toward(from, PixelPosition.FromWhole(130, 130)));
        Expect.Equal(Heading.FromTurn(3, 8), Heading.Toward(from, PixelPosition.FromWhole(70, 130)));
        Expect.Equal(Heading.FromTurn(5, 8), Heading.Toward(from, PixelPosition.FromWhole(70, 70)));
        Expect.Equal(Heading.FromTurn(7, 8), Heading.Toward(from, PixelPosition.FromWhole(130, 70)));

        // No distance points nowhere, and is answered as rightward.
        Expect.Equal(Heading.Right, Heading.Toward(from, from));
    }

    [Check]
    public void AShotAimedAtAPlaceArrivesThere()
    {
        // A 3-4-5 triangle: five pixels along the heading toward (30, 40) is three across and four down, to within the
        // one step of a turn the heading is taken to.
        Heading aim = Heading.Of(PixelOffset.FromWhole(30, 40));
        PixelVelocity velocity = aim.Velocity(Pixels.FromWhole(5));
        Expect.True((velocity.X - Pixels.FromWhole(3)).Abs() < Pixels.FromParts(0, 64), $"across is {velocity.X}");
        Expect.True((velocity.Y - Pixels.FromWhole(4)).Abs() < Pixels.FromParts(0, 64), $"down is {velocity.Y}");

        // Every step round points back along itself.
        for (int steps = 0; steps < Heading.PerTurn; steps += 37)
        {
            Heading heading = Heading.FromSteps(steps);
            Expect.Equal(heading, Heading.Of(heading.OnCircle(Pixels.FromWhole(4096))));
        }
    }

    [Check]
    public void AnOvalReachesItsOwnWidthAndHeight()
    {
        Pixels across = Pixels.FromWhole(40), down = Pixels.FromWhole(10);
        Expect.Equal(new PixelOffset(across, Pixels.Zero), Heading.Right.OnOval(across, down));
        Expect.Equal(new PixelOffset(Pixels.Zero, down), Heading.Down.OnOval(across, down));
        Expect.Equal(new PixelOffset(-across, Pixels.Zero), Heading.Left.OnOval(across, down));
        Expect.Equal(new PixelOffset(Pixels.Zero, -down), Heading.Up.OnOval(across, down));

        // A sixth of a turn round a circle is half its radius across, to within the one step the turn is taken to.
        Pixels sixth = Heading.FromTurn(1, 6).OnCircle(Pixels.FromWhole(100)).X;
        Expect.True((sixth - Pixels.FromWhole(50)).Abs() < Pixels.FromParts(0, 1024), $"across is {sixth}");
    }

    [Check]
    public void TheNearestWayIsTheOneItPointsMostAlong()
    {
        Expect.Equal(Compass.Right, Heading.FromTurn(-10, 360).NearestOfEight);
        Expect.Equal(Compass.DownRight, Heading.FromTurn(30, 360).NearestOfEight);
        Expect.Equal(Compass.Down, Heading.FromTurn(100, 360).NearestOfEight);
        Expect.Equal(Compass.UpLeft, Heading.FromTurn(225, 360).NearestOfEight);
        Expect.Equal(Compass.UpRight, Heading.FromTurn(310, 360).NearestOfEight);

        Expect.Equal(Compass.Right, Heading.FromTurn(30, 360).NearestOfFour);
        Expect.Equal(Compass.Down, Heading.FromTurn(50, 360).NearestOfFour);
        Expect.Equal(Compass.Left, Heading.FromTurn(200, 360).NearestOfFour);
        Expect.Equal(Compass.Up, Heading.FromTurn(300, 360).NearestOfFour);
        Expect.Equal(Compass.Right, Heading.FromTurn(350, 360).NearestOfFour);

        // Midway between two is the one clockwise of it.
        Expect.Equal(Compass.Down, Heading.FromTurn(1, 8).NearestOfFour);
        Expect.Equal(Compass.DownRight, Heading.FromTurn(1, 16).NearestOfEight);

        foreach (Compass way in Enum.GetValues<Compass>())
            Expect.Equal(way, Heading.Of(way).NearestOfEight);
    }

    [Check]
    public void AHeadingTurnsTowardAnotherTheShorterWayRound()
    {
        Heading upRight = Heading.FromTurn(7, 8), downRight = Heading.FromTurn(1, 8);
        Expect.Equal(Heading.PerTurn / 4, upRight.StepsTo(downRight));
        Expect.Equal(-Heading.PerTurn / 4, downRight.StepsTo(upRight));
        Expect.Equal(Heading.PerTurn / 2, Heading.Right.StepsTo(Heading.Left));

        // Across rightward, where the count of steps begins again.
        Expect.Equal(upRight.Turned(1000), upRight.TurnedToward(downRight, 1000));
        Expect.Equal(downRight.Turned(-1000), downRight.TurnedToward(upRight, 1000));

        // No farther off than the most it may turn, it comes to the other itself.
        Expect.Equal(downRight, upRight.TurnedToward(downRight, Heading.PerTurn / 4));
        Expect.Equal(Heading.Up, Heading.Up.TurnedToward(Heading.Up, 0));
    }
}
