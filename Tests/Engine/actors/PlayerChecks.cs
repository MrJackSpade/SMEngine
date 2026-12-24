using Engine.Actors;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of the player controller: its standard states and mechanics, as a player would see them.</summary>
public sealed class PlayerChecks
{
    /// <summary>A room sixteen tiles by six with nothing in it but a floor, whose top is at pixel 80.</summary>
    private static readonly string[] OpenRoom =
    [
        "................", "................", "................", "................", "................", "################",
    ];

    /// <summary>A player set down on the floor is on the ground, standing, with their full energy.</summary>
    [Check]
    public void ThePlayerArrivesStandingOnTheGround()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        Expect.True(world.Player.IsOnGround);
        Expect.True(world.Player.State is StandingState);
        Expect.Equal(99, world.Player.Inventory.Amount(Inventory.Energy));
    }

    /// <summary>Right held for thirty updates has the player running that way at exactly their top speed; let go for thirty, they stand still.</summary>
    [Check]
    public void HoldingRightRunsRightUpToTheTopSpeedAndLettingGoStops()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Step(30, GameAction.Right);
        Expect.True(world.Player.State is RunningState);
        Expect.Equal(world.Player.Moves(PlayerState.RunningMoves).Top, world.Player.Velocity.X);
        Expect.True(world.Player.Position.X > Pixels.FromWhole(60));
        Expect.Equal(Facing.Right, world.Player.Facing);

        world.Step(30);
        Expect.True(world.Player.State is StandingState);
        Expect.True(world.Player.Velocity.X.IsZero);
    }

    /// <summary>A jump lifts the player off the floor the update after, and ends with their feet at the floor's top again, in control.</summary>
    [Check]
    public void AJumpRisesAndComesBackDownToTheSameGround()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Press(GameAction.Jump);
        world.Step(1, GameAction.Jump);
        Expect.True(world.Player.State is JumpingState);
        Expect.True(world.Player.BodyRect.Bottom < 80);

        world.StepUntilLanded(GameAction.Jump);
        Expect.Equal(80, world.Player.BodyRect.Bottom);
        Expect.True(world.Player.State is StandingState or RunningState);
    }

    /// <summary>A jump held to its end goes higher than one let go of at once.</summary>
    [Check]
    public void LettingGoOfTheJumpEarlyMakesALowerJump()
    {
        Pixels Highest(bool held)
        {
            using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
            world.Press(GameAction.Jump);
            Pixels highest = world.Player.Position.Y;
            for (int update = 0; update < 200; update++)
            {
                world.Step(1, held ? [GameAction.Jump] : []);
                if (world.Player.Position.Y < highest)
                    highest = world.Player.Position.Y;
                if (update > 2 && world.Player.IsOnGround)
                    break;
            }

            return highest;
        }

        Expect.True(Highest(held: true) < Highest(held: false));
    }

    /// <summary>A player running at a wall ends exactly against its face.</summary>
    [Check]
    public void AWallStopsTheRun()
    {
        using var world = new StandInWorld(
            "................", "................", "................", "......#.........", "......#.........", "################")
            .StartAt(40, 80).Setup();
        world.Step(120, GameAction.Right);
        // The wall's left face is at pixel 96 and the player reaches 5 to the right of their middle.
        Expect.Equal(Pixels.FromWhole(91), world.Player.Position.X);
    }

    /// <summary>Down crouches the player and up stands them again, their body the height of each form an update after; the room here is always enough.</summary>
    [Check]
    public void CrouchingMakesTheBodyShorterAndStandingNeedsRoom()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Press(GameAction.Down);
        Expect.True(world.Player.State is CrouchingState);

        // A form taken as a state is entered is the player's body's from their next update.
        world.Step(1);
        Expect.Equal(world.Player.HalfHeightOf(Player.Crouching) * 2, world.Player.BodyRect.Height);

        world.Press(GameAction.Up);
        Expect.True(world.Player.State is StandingState);
        world.Step(1);
        Expect.Equal(world.Player.HalfHeightOf(Player.Standing) * 2, world.Player.BodyRect.Height);
    }

    /// <summary>A room sixteen tiles by eight with a floor and a wall up its left side.</summary>
    private static readonly string[] WalledRoom =
    [
        "#...............", "#...............", "#...............", "#...............", "#...............", "#...............", "#...............", "################",
    ];

    /// <summary>The jump pressed again in the air does nothing until the player's values give them a jump there, then launches them once, and once more only after they have landed.</summary>
    [Check]
    public void TheJumpPressedInTheAirJumpsAgainAsOftenAsTheValuesAllow()
    {
        using var world = new StandInWorld(WalledRoom).StartAt(120, 112).Setup();
        world.Press(GameAction.Jump);
        world.Step(12, GameAction.Jump);
        world.Step(1);
        world.Press(GameAction.Jump);
        Expect.Equal(0, world.Player.AirJumpsLeft);
        world.StepUntilLanded();

        world.Player.Values.AirJumps = 1;
        world.Press(GameAction.Jump);
        world.Step(12, GameAction.Jump);
        world.Step(20);
        Expect.False(world.Player.IsRising);
        Expect.Equal(1, world.Player.AirJumpsLeft);
        world.Press(GameAction.Jump);
        world.Step(1, GameAction.Jump);
        Expect.True(world.Player.State is JumpingState { FromGround: false });
        Expect.True(world.Player.IsRising);
        Expect.Equal(0, world.Player.AirJumpsLeft);

        world.Step(20);
        world.Press(GameAction.Jump);
        world.Step(1);
        Expect.False(world.Player.IsRising);
        world.StepUntilLanded();
        world.Step(1);
        Expect.Equal(1, world.Player.AirJumpsLeft);
    }

    /// <summary>A turn in the air between two jumps gives no jump in the air back: only the ground does (#5676).</summary>
    [Check]
    public void ATurnInTheAirGivesNoJumpInTheAirBack()
    {
        using var world = new StandInWorld(WalledRoom).StartAt(120, 112).Setup();
        world.Player.Values.AirJumps = 1;
        world.Press(GameAction.Jump);
        world.Step(12, GameAction.Jump);
        world.Step(20);
        world.Press(GameAction.Jump);
        world.Step(1, GameAction.Jump);
        Expect.Equal(0, world.Player.AirJumpsLeft);

        Facing before = world.Player.Facing;
        GameAction away = before == Facing.Right ? GameAction.Left : GameAction.Right;
        bool turned = false;
        for (int update = 0; update < 12; update++)
        {
            world.Step(1, away);
            turned |= world.Player.State is AirTurningState;
            Expect.Equal(0, world.Player.AirJumpsLeft);
        }

        Expect.True(turned);
        Expect.False(world.Player.IsOnGround);
        Expect.True(world.Player.Facing != before);
        world.Step(20);
        Expect.False(world.Player.IsOnGround);
        world.Press(GameAction.Jump);
        world.Step(1, GameAction.Jump);
        Expect.False(world.Player.IsRising);
        Expect.Equal(0, world.Player.AirJumpsLeft);
        world.StepUntilLanded();
        world.Step(1);
        Expect.Equal(1, world.Player.AirJumpsLeft);
    }

    /// <summary>In the air beside a wall, the jump pressed turns the player's back to the wall and jumps them off it, where their values let them; without that it does not.</summary>
    [Check]
    public void TheJumpPressedBesideAWallInTheAirJumpsOffIt()
    {
        using var world = new StandInWorld(WalledRoom).StartAt(60, 112).Setup();
        world.Press(GameAction.Jump);
        world.Step(40, GameAction.Jump, GameAction.Left);
        Expect.False(world.Player.IsOnGround);
        Expect.Equal(Facing.Left, world.Player.WallToJumpFrom());
        world.Press(GameAction.Jump);
        world.Step(1);
        Expect.False(world.Player.State is WallJumpingState);
        world.StepUntilLanded(GameAction.Left);

        world.Player.Values.CanWallJump = true;
        world.Press(GameAction.Jump);
        world.Step(40, GameAction.Jump, GameAction.Left);
        Expect.False(world.Player.IsOnGround);
        world.Press(GameAction.Jump);
        world.Step(1, GameAction.Jump);
        Expect.True(world.Player.State is WallJumpingState);
        Expect.Equal(Facing.Right, world.Player.Facing);
        Expect.True(world.Player.IsRising);
    }

    /// <summary>A player seized in a grip is held until presses of the pad's ways, each differing from the last counted, reach what frees them; then they stand.</summary>
    [Check]
    public void AGripHoldsThePlayerUntilTheyStruggleFree()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        var grip = new Grip(3);
        world.Player.Seize(grip);
        Expect.True(world.Player.State is GrippedState);
        world.Step(5, GameAction.Right);
        Expect.Equal(Pixels.FromWhole(40), world.Player.Position.X);

        world.Press(GameAction.Left);
        world.Press(GameAction.Left);
        world.Press(GameAction.Right);
        Expect.False(grip.IsBroken);
        Expect.True(world.Player.State is GrippedState);
        world.Press(GameAction.Left);
        Expect.True(grip.IsBroken);
        Expect.True(world.Player.Grip is null);
        Expect.False(world.Player.State is GrippedState);
    }

    /// <summary>A dash at its full speed is stored where the player's values let it be, is kept only so long, and with the jump pressed launches the player straight up, out of their control.</summary>
    [Check]
    public void AStoredDashIsKeptAWhileAndLaunchesThePlayer()
    {
        using var world = new StandInWorld(WalledRoom).StartAt(120, 112).Setup();
        world.Player.BeGivenDash(world.Player.DashCapNow);
        Expect.True(world.Player.DashIsFull);
        Expect.False(world.Player.StoreDash());

        world.Player.Values.StoredDashUpdates = 20;
        world.Player.Values.StoredDashLaunchSpeed = 4;
        Expect.True(world.Player.StoreDash());
        world.Step(21);
        Expect.False(world.Player.HasStoredDash);

        world.Player.BeGivenDash(world.Player.DashCapNow);
        Expect.True(world.Player.StoreDash());
        int bottom = world.Player.BodyRect.Bottom;
        world.Press(GameAction.Jump);
        Expect.True(world.Player.State is LaunchedState);
        Expect.False(world.Player.HasStoredDash);
        world.Step(3);
        Expect.True(world.Player.State is LaunchedState);
        Expect.True(world.Player.BodyRect.Bottom <= bottom - 12);
    }

    /// <summary>The first armour whose ability the player has divides a hit's damage, and one they have not divides nothing.</summary>
    [Check]
    public void TheFirstArmourThePlayerHasDividesAHit()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        var hit = new Hit(40, HitSide.Enemies, HitKind.Hazard);
        world.Player.Values.Armours = [new() { Ability = "plate", DividesBy = 4 }, new() { Ability = "mail", DividesBy = 2 }];
        Expect.Equal(40, world.Player.EnergyLostTo(hit));
        world.Player.Inventory.Grant("mail");
        Expect.Equal(20, world.Player.EnergyLostTo(hit));
        world.Player.Inventory.Grant("plate");
        Expect.Equal(10, world.Player.EnergyLostTo(hit));
        world.Player.Inventory.Switch("plate", false);
        Expect.Equal(20, world.Player.EnergyLostTo(hit));
    }

    /// <summary>With their energy gone a player with a reserve has it poured into their energy and lives; with none they die.</summary>
    [Check]
    public void AReserveSavesAPlayerWhoseEnergyIsGone()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Player.Values.ReserveAmount = "reserve";
        world.Player.Inventory.SetCapacity("reserve", 200);
        world.Player.Inventory.Add("reserve", 150);
        world.Player.Inventory.Lose(Inventory.Energy, 99);
        Expect.Equal(EmptyEnergy.Saved, world.Player.SettleEmptyEnergy(mayDie: true));
        Expect.Equal(99, world.Player.Inventory.Amount(Inventory.Energy));
        Expect.Equal(51, world.Player.Inventory.Amount("reserve"));
        Expect.Equal(EmptyEnergy.NotGone, world.Player.SettleEmptyEnergy(mayDie: true));

        world.Player.Inventory.Lose("reserve", 51);
        world.Player.Inventory.Lose(Inventory.Energy, 99);
        Expect.Equal(EmptyEnergy.Dying, world.Player.SettleEmptyEnergy(mayDie: true));
    }

    /// <summary>The command to take the low form leaves the player crouching until the game's values allow it, and then has their body that form's height.</summary>
    [Check]
    public void CrawlingIsOffUntilTheGameSwitchesItOn()
    {
        // Down crouches the player; rolling up is the command to (#5254), which the stand-in's scheme gives by an input
        // of its own.
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Press(GameAction.Down);
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is CrouchingState);

        world.Player.Values.CanCrawl = true;
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is CrawlingState);
        world.Step(1);
        Expect.Equal(world.Player.HalfHeightOf(Player.Crawling) * 2, world.Player.BodyRect.Height);
    }

    /// <summary>A low form that needs a piece of equipment is not taken without it, is once it is granted, and may not be while it is switched off.</summary>
    [Check]
    public void AMechanicThatNeedsEquipmentWaitsForItToBeSwitchedOn()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Player.Values.CanCrawl = true;
        world.Player.Values.CrawlNeeds = "low form";
        world.Press(GameAction.Down);
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is CrouchingState);

        world.Player.Inventory.Grant("low form");
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is CrawlingState);

        world.Player.Inventory.Switch("low form", false);
        Expect.False(world.Player.MayCrawl);
    }

    /// <summary>In the low form the player goes in under a ceiling one tile up, where up leaves them in it.</summary>
    [Check]
    public void TheLowFormFitsUnderALowCeilingAndCannotStandUpThere()
    {
        // A passage one tile high: only the low form fits.
        using var world = new StandInWorld(
            "................", "................", "................", "....########....", "................", "################")
            .StartAt(40, 80).Setup();
        world.Player.Values.CanCrawl = true;
        world.Press(GameAction.Down);
        world.Press(GameAction.Crawl);
        world.Step(80, GameAction.Right);
        Expect.True(world.Player.Position.X > Pixels.FromWhole(100));

        world.Press(GameAction.Up);
        Expect.True(world.Player.State is CrawlingState);
        Expect.Equal(world.Player.HalfHeightOf(Player.Crawling) * 2, world.Player.BodyRect.Height);
    }

    /// <summary>A jump in the low form brings the player to a crouch on the ground, or, where the game allows it, lifts them in that form.</summary>
    [Check]
    public void TheLowFormJumpsOnlyWhenTheGameAllowsIt()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Player.Values.CanCrawl = true;
        world.Press(GameAction.Down);
        world.Press(GameAction.Crawl);
        world.Press(GameAction.Jump);

        // With no leave to jump in the low form, the jump stands the player up to a crouch, on the ground still.
        world.Step(1);
        Expect.True(world.Player.State is CrouchingState);
        Expect.Equal(80, world.Player.BodyRect.Bottom);

        world.Player.Values.CanJumpWhileCrawling = true;
        world.Press(GameAction.Crawl);
        Expect.True(world.Player.State is CrawlingState);
        world.Press(GameAction.Jump);
        world.Step(2);
        Expect.True(world.Player.BodyRect.Bottom < 80);
        Expect.True(world.Player.State is CrawlingState);
    }

    /// <summary>A hit takes its damage and knocks the player the way it goes; another in that time is ignored, and once it is over they can be hurt and are in control.</summary>
    [Check]
    public void AHitCostsEnergyKnocksThePlayerBackAndLeavesThemBrieflyUnhurtable()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80).Setup();
        var hit = new Hit(30, HitSide.Enemies, HitKind.Contact) { Direction = PixelOffset.FromWhole(1, 0) };

        Expect.Equal(Engine.World.HitResult.Hurt, world.Player.TakeHit(hit, world.Player.Hurtbox));
        Expect.Equal(69, world.Player.Inventory.Amount(Inventory.Energy));
        Expect.True(world.Player.IsInvincible);
        Expect.Equal(Engine.World.HitResult.Ignored, world.Player.TakeHit(hit, world.Player.Hurtbox));

        // The knockback is taken up on the player's next update, after they have moved.
        world.Step(1);
        Expect.True(world.Player.State is KnockedBackState);
        world.Step(4);
        Expect.True(world.Player.Position.X > Pixels.FromWhole(100));
        world.Step(world.Player.Values.InvincibleUpdates);
        Expect.False(world.Player.IsInvincible);
        Expect.True(world.Player.State.InControl);
    }

    /// <summary>When the player was last hurt is the update a hit landed on, and is not moved by energy taken from them without one.</summary>
    [Check]
    public void AHitIsNotedAndEnergyLostAnyOtherWayIsNot()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80).Setup();
        long before = world.Player.HurtAt;
        world.Player.Inventory.Lose(Inventory.Energy, 10);
        world.Step(1);
        Expect.Equal(before, world.Player.HurtAt);

        world.Player.TakeHit(new Hit(30, HitSide.Enemies, HitKind.Contact), world.Player.Hurtbox);
        Expect.Equal(world.Player.Room.Session.Clock.Updates, world.Player.HurtAt);
    }

    /// <summary>A hit of more than the player's energy has them dying by the end of the update after it.</summary>
    [Check]
    public void LosingAllEnergyStartsThePlayerDying()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80).Setup();
        world.Player.TakeHit(new Hit(500, HitSide.Enemies, HitKind.Contact), world.Player.Hurtbox);

        // Energy that has run out is settled as the update ends.
        world.Step(1);
        Expect.True(world.Player.State is DyingState);
    }

    /// <summary>A player held does not move at all for right pressed, and does once released.</summary>
    [Check]
    public void BeingHeldStopsThePlayerUntilTheyAreReleased()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80).Setup();
        world.Player.Hold();
        world.Step(20, GameAction.Right);
        Expect.Equal(Pixels.FromWhole(100), world.Player.Position.X);
        world.Player.Release();
        world.Step(20, GameAction.Right);
        Expect.True(world.Player.Position.X > Pixels.FromWhole(100));
    }

    /// <summary>
    /// No more is added than there is room for, and no more spent than is held; what was never held is full. Equipment granted
    /// is on, stays owned switched off, and what is not owned cannot be switched.
    /// </summary>
    [Check]
    public void ABlockThatTakesMomentumLeavesAPlainPlayerNoSpeedAcross()
    {
        string[] open = ["................", "................", "................", "................", "................", "################"];
        string[] mired = ["................", "................", "................", "................", "..MMMMMMMMMMMM..", "################"];
        using var free = new StandInWorld(open).StartAt(40, 80).Setup();
        using var held = new StandInWorld(mired).StartAt(40, 80).Setup();
        free.Step(40, GameAction.Right);
        held.Step(40, GameAction.Right);
        Expect.True(free.Player.Position.X > Pixels.FromWhole(40));
        Expect.True(held.Player.Position.X < free.Player.Position.X);
    }

    [Check]
    public void TheInventoryKeepsAmountsWithinTheirCapacity()
    {
        var inventory = new Inventory();
        inventory.SetCapacity("rockets", 5);
        Expect.Equal(5, inventory.Add("rockets", 8));
        Expect.True(inventory.IsFull("rockets"));
        Expect.True(inventory.Spend("rockets", 2));
        Expect.False(inventory.Spend("rockets", 9));
        Expect.Equal(3, inventory.Amount("rockets"));
        Expect.True(inventory.IsFull("never held"));

        inventory.Grant("boots");
        Expect.True(inventory.IsOn("boots"));
        inventory.Switch("boots", false);
        Expect.True(inventory.Owns("boots"));
        Expect.False(inventory.IsOn("boots"));
        Expect.Throws<InvalidOperationException>(() => inventory.Switch("not owned", true));
    }
}
