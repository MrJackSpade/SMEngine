using Engine.Actors;
using Engine.Actors.Components;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of a hold on the player: taking, keeping, the struggle, the drain, and letting go when its holder cannot hold.</summary>
public sealed class HoldChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static readonly GameInput Nothing = new([], []);

    private static StandInWorld WorldWith(out HoldingEnemy holder, Hold hold)
    {
        var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("holder.json", """{ "health": 50, "contact_damage": 0 }""");
        holder = world.Place(new HoldingEnemy(hold) { Name = "Holder", DataFile = "holder.json" }, 200, 40);
        world.Setup();
        return world;
    }

    [Check]
    public void AHoldTakesThePlayerKeepsThemWhereItMeansToAndLetsThemGo()
    {
        var hold = new Hold();
        using var world = WorldWith(out _, hold);
        int letGo = 0;
        hold.LetGoOf += () => letGo++;

        hold.Take(world.Player);
        Expect.True(hold.Holds);
        Expect.True(world.Player.State is HeldState);
        hold.Keep(PixelPosition.FromWhole(120, 60));
        Expect.Equal(PixelPosition.FromWhole(120, 60), world.Player.Position);
        Expect.Throws<InvalidOperationException>(() => hold.Take(world.Player));

        hold.LetGo();
        Expect.False(hold.Holds);
        Expect.False(world.Player.State is HeldState);
        hold.LetGo();
        Expect.Equal(1, letGo);
    }

    /// <summary>
    /// One taken as they were goes on in what they were doing as they are let go, and is left as they are where
    /// something else has since let them out of the hold.
    /// </summary>
    [Check]
    public void OneTakenAsTheyWereIsGivenControlBackOnlyWhileStillHeld()
    {
        var hold = new Hold();
        using var world = WorldWith(out _, hold);
        PlayerState before = world.Player.State;

        hold.TakeAsTheyAre(world.Player, shownStill: true);
        Expect.True(world.Player.State is HeldState);
        hold.LetGo();
        Expect.True(ReferenceEquals(before, world.Player.State));

        hold.TakeAsTheyAre(world.Player, shownStill: true);
        world.Player.Release();
        PlayerState since = world.Player.State;
        hold.LetGo();
        Expect.True(ReferenceEquals(since, world.Player.State));
        Expect.False(hold.Holds);
    }

    [Check]
    public void AStruggleOfEnoughPressesBreaksAHoldThatCanBeStruggledOutOf()
    {
        var hold = new Hold { StrugglesToBreak = 3 };
        using var world = WorldWith(out _, hold);
        hold.Take(world.Player);
        var press = new GameInput([GameAction.Left], [GameAction.Left]);

        Expect.True(hold.Step(Nothing));
        Expect.True(hold.Step(press));
        Expect.True(hold.Step(new GameInput([GameAction.Left], [])));
        Expect.True(hold.Step(press));
        Expect.False(hold.Step(press));
        Expect.False(world.Player.State is HeldState);
    }

    [Check]
    public void AHoldThatDrainsSapsThePlayerAtItsInterval()
    {
        var hold = new Hold { Drain = new Hit(5, HitSide.Enemies, HitKind.Contact), DrainEvery = 4 };
        using var world = WorldWith(out _, hold);
        hold.Take(world.Player);
        int before = world.Player.Inventory.Amount(Inventory.Energy);
        for (int update = 0; update < 3; update++)
            hold.Step(Nothing);
        Expect.Equal(before, world.Player.Inventory.Amount(Inventory.Energy));
        hold.Step(Nothing);
        Expect.True(world.Player.Inventory.Amount(Inventory.Energy) < before, "the fourth update of the hold drains");
    }

    [Check]
    public void AnEnemysHoldIsLetGoAsItDiesAndAsItIsFrozen()
    {
        var hold = new Hold();
        using var world = WorldWith(out HoldingEnemy holder, hold);
        hold.Take(world.Player);
        holder.BeginStatus(Enemy.Frozen, 100);
        Expect.False(hold.Holds);

        hold.Take(world.Player);
        holder.Die();
        Expect.False(hold.Holds);
        Expect.False(world.Player.State is HeldState);
    }
}

/// <summary>A stand-in enemy that keeps a hold on the player.</summary>
public partial class HoldingEnemy : StandInEnemy
{
    /// <summary>A stand-in enemy whose hold is <paramref name="hold"/>.</summary>
    public HoldingEnemy(Hold hold) => NewHold(hold);

    /// <summary>For the engine, which makes nodes with no arguments.</summary>
    public HoldingEnemy()
        : this(new Hold())
    {
    }
}
