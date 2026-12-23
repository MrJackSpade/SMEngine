using Engine.Actors;
using Engine.Input;
using Engine.Shared;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of a carrier, and of the ride that outlasts a room.</summary>
public sealed class CarrierChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    [Check]
    public void ACarrierTakesWhoStandsOnItCarriesThemAlongItsLineAndLetsThemGo()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var carrier = world.Place(new Carrier { Name = "Lift", Travels = new Vector2I(0, -32), Speed = 2, HoldsAt = new Vector2I(0, -20) }, 100, 72);
        world.Setup();

        world.Step(1);
        Expect.True(world.Player.State is HeldState);
        Expect.Equal(Carrier.Doing.Carrying, carrier.Does);

        world.Step(4);
        Expect.Equal(carrier.Position + PixelOffset.FromWhole(0, -20), world.Player.Position);
        Expect.True(carrier.Position.Y.Whole < 72 && carrier.Position.Y.Whole > 40);

        for (int update = 0; update < 40 && carrier.Does == Carrier.Doing.Carrying; update++)
            world.Step(1);
        Expect.Equal(PixelPosition.FromWhole(100, 40), carrier.Position);
        Expect.True(carrier.IsAtFarEnd);
        Expect.False(world.Player.State is HeldState);
    }

    [Check]
    public void ACarrierThatIsAskedWaitsForItsAction()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var carrier = world.Place(
            new Carrier { Name = "Lift", Takes = Carrier.Taking.Asked, AskedBy = GameAction.Up.Name, Travels = new Vector2I(0, -32) }, 100, 72);
        world.Setup();

        world.Step(5);
        Expect.False(world.Player.State is HeldState);
        world.Press(GameAction.Up);
        Expect.True(world.Player.State is HeldState);
        Expect.Equal(Carrier.Doing.Carrying, carrier.Does);
    }

    [Check]
    public void ARideUnderWayIsFinishedByTheCarrierOfItsNameInTheRoomReached()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var other = world.Place(new Carrier { Name = "Other", Ride = "cellar", Travels = new Vector2I(0, -32) }, 200, 72);
        var carrier = world.Place(new Carrier { Name = "Lift", Ride = "tower", Travels = new Vector2I(0, -32), Speed = 4 }, 40, 72);
        world.Session.Service<CarriedRide>().Leave("tower");
        world.Setup();

        // It begins at its far end with the player on it; the carrier of another ride is left alone.
        Expect.False(world.Session.Service<CarriedRide>().IsUnderWay);
        Expect.Equal(PixelPosition.FromWhole(40, 40), carrier.Position);
        Expect.Equal(Carrier.Doing.Carrying, carrier.Does);
        Expect.Equal(Carrier.Doing.Waiting, other.Does);
        Expect.True(world.Player.State is HeldState);

        for (int update = 0; update < 40 && carrier.Does == Carrier.Doing.Carrying; update++)
            world.Step(1);
        Expect.Equal(PixelPosition.FromWhole(40, 72), carrier.Position);
        Expect.False(carrier.IsAtFarEnd);
        Expect.False(world.Player.State is HeldState);
    }
}
