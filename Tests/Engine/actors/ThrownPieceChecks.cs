using Engine.Actors;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of pieces thrown off something: falling, slowing, lasting their flight, and thrown as a set.</summary>
public sealed class ThrownPieceChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static Pixels Whole(int pixels) => Pixels.FromWhole(pixels);

    private static FrameTimeline Looping() => new([new TimelineStep("", 1, [])], 0);

    [Check]
    public void AFlightPullsDownToItsLimitAndSlowsAcrossToRest()
    {
        var flight = new Flight(Whole(2), FallLimit: Whole(3), Drag: Whole(1));

        PixelVelocity speed = flight.After(new PixelVelocity(Whole(-2), Whole(-1)));
        Expect.Equal(new PixelVelocity(Whole(-1), Whole(1)), speed);
        speed = flight.After(speed);
        Expect.Equal(new PixelVelocity(Pixels.Zero, Whole(3)), speed);
        Expect.Equal(speed, flight.After(speed));
    }

    [Check]
    public void AThrownPieceFallsAsItFliesAndIsGoneWhenItsFlightIsOver()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Setup();
        Effect piece = Effect.Thrown(Looping(), PixelPosition.FromWhole(100, 40), new PixelVelocity(Whole(2), Whole(-3)), new Flight(Whole(1), LastsUpdates: 5));
        Expect.True(world.Room.Spawn(piece));

        // Left between updates, it is left on the one to come, and first flies on the update after, as an effect does.
        world.Step(4);
        Expect.Equal(PixelPosition.FromWhole(106, 34), piece.Position);

        // Its sixth update of flight is one more than it lasts: it is gone then, and moves no more.
        world.Step(5);
        Expect.Equal(PixelPosition.FromWhole(112, 37), piece.Position);
    }

    [Check]
    public void ASetOfPiecesIsThrownFromOneCall()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Setup();
        PixelVelocity[] speeds = [new(Whole(-1), Whole(-2)), new(Whole(1), Whole(-2)), new(Pixels.Zero, Whole(-3))];

        IReadOnlyList<Effect> pieces = Effect.ThrowAll(world.Room, Looping(), PixelPosition.FromWhole(100, 40), speeds, new Flight(Whole(1)));

        Expect.Equal(3, pieces.Count);
        // Thrown between updates, they first fly on the second.
        world.Step(3);
        Expect.Equal(PixelPosition.FromWhole(98, 37), pieces[0].Position);
        Expect.Equal(PixelPosition.FromWhole(102, 37), pieces[1].Position);
        Expect.Equal(PixelPosition.FromWhole(100, 35), pieces[2].Position);
    }
}
