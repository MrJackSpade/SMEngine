using Engine.Actors;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of what an enemy can ask about the player.</summary>
public sealed class EnemySensesChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static readonly string[] WalledRoom = ["................", "................", ".......#........", ".......#........", ".......#........", "################"];

    [Check]
    public void TheReachIsNotWithinItselfAndABoxNeedsBothWays()
    {
        // The player stands with its place at (40, 64): 80 across from the enemy and 8 above it.
        using var world = WorldWith(OpenRoom, 40, out SensingEnemy enemy, 120, 72);
        int across = Math.Abs(world.Player.Position.X.Whole - 120), down = Math.Abs(world.Player.Position.Y.Whole - 72);

        Expect.True(enemy.WithinAcross(across + 1));
        Expect.False(enemy.WithinAcross(across));
        Expect.True(enemy.WithinDown(down + 1));
        Expect.False(enemy.WithinDown(down));
        Expect.True(enemy.Within(across + 1, down + 1));
        Expect.False(enemy.Within(across + 1, down));
        Expect.False(enemy.Within(across, down + 1));
    }

    [Check]
    public void ThePlayerIsAheadOnTheSideTheEnemyFaces()
    {
        using var world = WorldWith(OpenRoom, 40, out SensingEnemy enemy, 120, 72);
        enemy.Facing = Facing.Left;
        Expect.True(enemy.Ahead);
        Expect.True(enemy.AheadWithin(200));
        Expect.False(enemy.AheadWithin(16));
        enemy.Facing = Facing.Right;
        Expect.False(enemy.Ahead);
        Expect.False(enemy.AheadWithin(200));
    }

    [Check]
    public void ThePlayerFacesTheEnemyWhenLookingItsWay()
    {
        using var world = WorldWith(OpenRoom, 40, out SensingEnemy enemy, 120, 72);
        world.Player.Facing = Facing.Right;
        Expect.True(enemy.Faced);
        world.Player.Facing = Facing.Left;
        Expect.False(enemy.Faced);
    }

    [Check]
    public void AWallBetweenThemBreaksTheLineAndOpenAirDoesNot()
    {
        using var open = WorldWith(OpenRoom, 40, out SensingEnemy seen, 200, 64);
        Expect.True(seen.SeesPlayer);

        using var walled = WorldWith(WalledRoom, 40, out SensingEnemy hidden, 200, 64);
        Expect.False(hidden.SeesPlayer);

        // Over the wall's top the line is clear.
        Expect.True(walled.Room.HasClearLine(PixelPosition.FromWhole(40, 16), PixelPosition.FromWhole(200, 16)));
    }

    private static StandInWorld WorldWith(string[] rows, int playerX, out SensingEnemy enemy, int x, int y)
    {
        var world = new StandInWorld(rows).StartAt(playerX, 80);
        enemy = world.Place(new SensingEnemy { Name = "Enemy" }, x, y);
        world.Setup();
        return world;
    }
}

/// <summary>A stand-in enemy that lets a check ask what every enemy can ask about the player.</summary>
public partial class SensingEnemy : StandInEnemy
{
    public bool WithinAcross(int reach) => PlayerWithinAcross(reach);

    public bool WithinDown(int reach) => PlayerWithinDown(reach);

    public bool Within(int across, int down) => PlayerWithin(across, down);

    public bool Ahead => PlayerIsAhead;

    public bool AheadWithin(int reach) => PlayerAheadWithin(reach);

    public bool Faced => PlayerFacesIt;

    public bool SeesPlayer => HasClearLineToPlayer();
}
