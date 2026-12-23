using Engine.Collision;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of the moves every enemy has: across and down by a distance, whether it stands on ground, and the way they are tried.</summary>
public sealed class EnemyMovesChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    [Check]
    public void AnEnemyMovesDownUntilTheGroundStopsItAndThenStandsOnIt()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var enemy = world.Place(new MovingEnemy { Name = "Enemy" }, 120, 40);
        world.Setup();

        Expect.False(enemy.OnGround);
        Expect.False(enemy.Down(Pixels.FromWhole(8)).Blocked);
        Expect.Equal(48, enemy.Position.Y.Whole);

        // The floor's top is at 80, and its body reaches 8 below its place.
        Expect.True(enemy.Down(Pixels.FromWhole(64)).Blocked);
        Expect.Equal(72, enemy.Position.Y.Whole);
        Expect.True(enemy.OnGround);
    }

    [Check]
    public void AnEnemyMovesAcrossByADistanceAndIsStoppedByTheRoomsEdgeBlocks()
    {
        using var world = new StandInWorld("........#", "........#", "#########").StartAt(24, 32);
        var enemy = world.Place(new MovingEnemy { Name = "Enemy" }, 100, 24);
        world.Setup();

        Expect.False(enemy.Across(Pixels.FromWhole(-10)).Blocked);
        Expect.Equal(90, enemy.Position.X.Whole);
        Expect.True(enemy.Across(Pixels.FromWhole(64)).Blocked);
        Expect.Equal(120, enemy.Position.X.Whole);
    }

    [Check]
    public void TheWayAnEnemysMovesAreTriedIsTheDefinitionsPlainly()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        var enemy = world.Place(new MovingEnemy { Name = "Enemy" }, 120, 40);
        world.Setup();
        Expect.Equal(MoveOptions.AmongBlocks, enemy.Way);
        Expect.Equal(world.Session.Definition.EnemyMovesAcross, enemy.WayAcross);
    }
}

/// <summary>A stand-in enemy that lets a check make the moves every enemy has.</summary>
public partial class MovingEnemy : StandInEnemy
{
    /// <summary>Moves it across by <paramref name="distance"/>.</summary>
    public MoveResult Across(Pixels distance) => MoveAcrossBy(distance);

    /// <summary>Moves it down by <paramref name="distance"/>.</summary>
    public MoveResult Down(Pixels distance) => MoveDownBy(distance);

    /// <summary>Whether it stands on ground.</summary>
    public bool OnGround => IsOnGround;

    /// <summary>How its moves are tried.</summary>
    public MoveOptions Way => Moves;

    /// <summary>How its moves across are tried.</summary>
    public MoveOptions WayAcross => MovesAcross;
}
