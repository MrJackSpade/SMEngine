using Engine.Shared;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of a spawner's places, its rule for choosing among them, and its taking back what it made.</summary>
public sealed class SpawnerChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static Godot.Collections.Array<Vector2I> Three => [new Vector2I(50, 40), new Vector2I(100, 40), new Vector2I(150, 40)];

    [Check]
    public void ASpawnerWithPlacesTakesThemInTurn()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var spawner = world.Place(new StandInSpawner { Name = "Pipe", IntervalUpdates = 5, MaxAlive = 1, Places = Three }, 200, 40);
        world.Setup();

        Expect.Equal(0, spawner.HeldPlace);
        Expect.Equal(PixelPosition.FromWhole(50, 40), world.Room.Enemies[0].Position);

        world.Room.Enemies[0].Die();
        world.Step(10);
        Expect.Equal(1, spawner.HeldPlace);
        Expect.Equal(PixelPosition.FromWhole(100, 40), world.Room.Enemies[0].Position);
    }

    [Check]
    public void SpawnersThatShareASetOfPlacesNeverHoldTheSameOne()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var first = world.Place(new StandInSpawner { Name = "First", MaxAlive = 1, Places = Three, PlaceSet = "pipes" }, 200, 40);
        var second = world.Place(new StandInSpawner { Name = "Second", MaxAlive = 1, Places = Three, PlaceSet = "pipes" }, 200, 40);
        var alone = world.Place(new StandInSpawner { Name = "Alone", MaxAlive = 1, Places = Three }, 200, 40);
        world.Setup();

        Expect.Equal(0, first.HeldPlace);
        Expect.Equal(1, second.HeldPlace);
        Expect.Equal(0, alone.HeldPlace);
    }

    [Check]
    public void APlaceIsChosenByWhetherItIsInView()
    {
        Godot.Collections.Array<Vector2I> places = [new Vector2I(5000, 5000), new Vector2I(100, 40)];
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var seen = world.Place(new StandInSpawner { Name = "Seen", MaxAlive = 1, Places = places, Chooses = Spawner.PlaceChoice.InViewFirst }, 200, 40);
        var unseen = world.Place(new StandInSpawner { Name = "Unseen", MaxAlive = 1, Places = places, Chooses = Spawner.PlaceChoice.OutOfView }, 200, 40);
        var none = world.Place(
            new StandInSpawner { Name = "None", MaxAlive = 1, Places = [new Vector2I(100, 40)], Chooses = Spawner.PlaceChoice.OutOfView }, 200, 40);
        world.Setup();

        Expect.Equal(1, seen.HeldPlace);
        Expect.Equal(0, unseen.HeldPlace);
        Expect.Equal(-1, none.HeldPlace);
        Expect.Equal(0, none.AliveCount);
    }

    [Check]
    public void WhatASpawnerMadeComesHomeAndIsMadeAgain()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var spawner = world.Place(new StandInSpawner { Name = "Hive", IntervalUpdates = 5, MaxAlive = 1 }, 200, 40);
        world.Setup();
        var made = world.Room.Enemies[0];

        spawner.TakeBack(made);
        Expect.True(made.IsDead);
        Expect.Equal(0, spawner.AliveCount);

        world.Step(10);
        Expect.Equal(1, spawner.AliveCount);
        Expect.Throws<InvalidOperationException>(() => spawner.TakeBack(made));
    }
}
