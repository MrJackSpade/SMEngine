using Engine.Actors;
using Engine.Collision;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of what a platformer's player is given by their values: grace off a ledge, a jump pressed before landing, a dodge, and a dash let go.</summary>
public sealed class PlayerFeelChecks
{
    /// <summary>A room with a floor at pixel 80 across its left half, and a floor at pixel 144 under all of it.</summary>
    private static readonly string[] LedgeRoom =
    [
        .. Enumerable.Repeat(new string('.', 16), 5), "########........", .. Enumerable.Repeat(new string('.', 16), 3), new string('#', 16),
    ];

    /// <summary>A room sixteen tiles by ten with a floor at pixel 144.</summary>
    private static readonly string[] TallRoom = [.. Enumerable.Repeat(new string('.', 16), 9), new string('#', 16)];

    /// <summary>Runs the player right off the ledge, and two updates on.</summary>
    private static void WalkOffTheLedge(StandInWorld world)
    {
        for (int update = 0; world.Player.State is not FallingState; update++)
        {
            world.Step(1, GameAction.Right);
            Expect.True(update < 200, "the player never walks off the ledge");
        }

        world.Step(2, GameAction.Right);
    }

    /// <summary>Plainly a jump pressed just off a ledge does nothing; with grace it jumps as from the ground, and after the grace it does not.</summary>
    [Check]
    public void AJumpPressedJustOffALedgeJumpsWhereThePlayerHasGrace()
    {
        using var plain = new StandInWorld(LedgeRoom).StartAt(100, 80).Setup();
        WalkOffTheLedge(plain);
        plain.Press(GameAction.Jump);
        Expect.True(plain.Player.State is FallingState, $"plainly the state is {plain.Player.State.GetType().Name}");

        using var graced = new StandInWorld(LedgeRoom).StartAt(100, 80).Setup();
        graced.Player.Values.LedgeGraceUpdates = 6;
        WalkOffTheLedge(graced);
        graced.Press(GameAction.Jump);
        Expect.True(graced.Player.State is JumpingState, $"with grace the state is {graced.Player.State.GetType().Name}");

        using var late = new StandInWorld(LedgeRoom).StartAt(100, 80).Setup();
        late.Player.Values.LedgeGraceUpdates = 6;
        WalkOffTheLedge(late);
        late.Step(6, GameAction.Right);
        late.Press(GameAction.Jump);
        Expect.True(late.Player.State is FallingState, $"after the grace the state is {late.Player.State.GetType().Name}");
    }

    /// <summary>
    /// Plainly a jump pressed and let go in the air is forgotten by the landing; kept, it jumps on the update after the landing,
    /// something being held then, as a kept press counts only while something is.
    /// </summary>
    [Check]
    public void AJumpPressedBeforeLandingJumpsWhereThePressIsKept()
    {
        using var plain = new StandInWorld(TallRoom).StartAt(100, 120).Setup();
        plain.Press(GameAction.Jump);
        plain.StepUntilLanded();
        plain.Step(1, GameAction.Right);
        Expect.False(plain.Player.State is JumpingState, $"plainly the state is {plain.Player.State.GetType().Name}");

        using var kept = new StandInWorld(TallRoom).StartAt(100, 120).Setup();
        kept.Player.Values.JumpPressBufferUpdates = 120;
        kept.Press(GameAction.Jump);
        kept.StepUntilLanded();
        kept.Step(1, GameAction.Right);
        Expect.True(kept.Player.State is JumpingState, $"with the press kept the state is {kept.Player.State.GetType().Name}");
    }

    /// <summary>A dodge moves the player ahead for its updates, and no hit lands on them meanwhile; once it is over one does.</summary>
    [Check]
    public void NoHitLandsDuringADodge()
    {
        using var world = new StandInWorld(TallRoom).StartAt(60, 144).Setup();
        world.Step(3);
        world.Press(GameAction.Crawl);
        Expect.False(world.Player.State is DodgingState, "plainly there is no dodge");

        using var dodger = new StandInWorld(TallRoom).StartAt(60, 144).Setup();
        (dodger.Player.Values.DodgeAction, dodger.Player.Values.DodgeSpeed, dodger.Player.Values.DodgeUpdates) = (GameAction.Crawl.Name, 4, 6);
        dodger.Step(3);
        int from = dodger.Player.Position.X.Whole;
        Collider part = EntityNode.ColliderOf(dodger.Player, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        int energy = dodger.Player.Inventory.Amount(Inventory.Energy);

        dodger.Press(GameAction.Crawl);
        Expect.True(dodger.Player.State is DodgingState, $"the state is {dodger.Player.State.GetType().Name}");
        dodger.Player.TakeHit(new Hit(10, HitSide.Enemies, HitKind.Contact), part);
        Expect.Equal(energy, dodger.Player.Inventory.Amount(Inventory.Energy));

        dodger.Step(10);
        Expect.False(dodger.Player.State is DodgingState);
        Expect.Equal(from + 24, dodger.Player.Position.X.Whole);
        dodger.Player.TakeHit(new Hit(10, HitSide.Enemies, HitKind.Contact), part);
        Expect.True(dodger.Player.Inventory.Amount(Inventory.Energy) < energy, "a hit lands once the dodge is over");
    }

    /// <summary>A dodge with a wait cannot be made again until the wait is over.</summary>
    [Check]
    public void ADodgeWithAWaitCannotBeMadeAgainUntilTheWaitIsOver()
    {
        using var world = new StandInWorld(TallRoom).StartAt(60, 144).Setup();
        Engine.Values.PlayerValues values = world.Player.Values;
        (values.DodgeAction, values.DodgeSpeed, values.DodgeUpdates, values.DodgeWaitUpdates) = (GameAction.Crawl.Name, 2, 4, 10);
        world.Step(3);
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is DodgingState, $"the state is {world.Player.State.GetType().Name}");
        for (int update = 0; world.Player.State is DodgingState; update++)
        {
            world.Step(1);
            Expect.True(update < 30, "the dodge does not end");
        }

        Expect.True(world.Player.WaitsToDodge);
        world.Step(9);
        world.Press(GameAction.Crawl);
        Expect.False(world.Player.State is DodgingState, "ten updates after it ended the wait still holds");
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is DodgingState, "on the eleventh it is over");
    }

    /// <summary>A dodge with a hit hurts what the body passes through, once.</summary>
    [Check]
    public void ADodgeWithAHitHurtsWhatItPassesThroughOnce()
    {
        using var world = new StandInWorld(TallRoom).StartAt(60, 144);
        world.Assets.With("enemy.json", """{ "health": 100, "contact_damage": 0 }""");
        var enemy = world.Place(new StandInEnemy { Name = "Enemy", DataFile = "enemy.json" }, 100, 136);
        world.Setup();
        Engine.Values.PlayerValues values = world.Player.Values;
        (values.DodgeAction, values.DodgeSpeed, values.DodgeUpdates) = (GameAction.Crawl.Name, 4, 20);
        values.DodgeHit = new Engine.Values.DodgeHitData { Damage = 25, Kinds = ["dash"] };
        world.Step(3);

        world.Press(GameAction.Crawl);
        world.Step(25);

        Expect.True(world.Player.Position.X.Whole > 116, "they passed through it");
        Expect.Equal(75, enemy.Health.Current);
    }

    /// <summary>Plainly a dash built by holding its action is kept when the action is let go; where the values say so it is lost.</summary>
    [Check]
    public void ADashIsLostAsItsActionIsLetGoWhereTheValuesSaySo()
    {
        using var plain = new StandInWorld(TallRoom).StartAt(40, 144).Setup();
        plain.Player.Values.DashAction = GameAction.Attack.Name;
        plain.Step(20, GameAction.Right, GameAction.Attack);
        Expect.False(plain.Player.DashSpeed.IsZero, "holding the action builds a dash");
        plain.Step(2, GameAction.Right);
        Expect.False(plain.Player.DashSpeed.IsZero, "plainly it is kept");

        using var lost = new StandInWorld(TallRoom).StartAt(40, 144).Setup();
        (lost.Player.Values.DashAction, lost.Player.Values.DashEndsWhenLetGo) = (GameAction.Attack.Name, true);
        lost.Step(20, GameAction.Right, GameAction.Attack);
        Expect.False(lost.Player.DashSpeed.IsZero, "holding the action builds a dash");
        lost.Step(2, GameAction.Right);
        Expect.True(lost.Player.DashSpeed.IsZero);
        Expect.False(lost.Player.HasMomentum);
    }
}
