using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.Actors;
using Engine.Tests.Core;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of the room objects: barriers, items, stations, spawners, hazards and boss encounters.</summary>
public sealed class ObjectsChecks
{
    /// <summary>A room 256 pixels wide with ground from 80 down.</summary>
    private static readonly string[] OpenRoom =
    [
        "................", "................", "................", "................", "................", "################",
    ];

    /// <summary>The kind of hit the red doors here accept.</summary>
    private static readonly HitKind Rocket = new("rocket");

    /// <summary>A kind of hit that opens a red door at once, where its data says so.</summary>
    private static readonly HitKind Super = new("big rocket");

    /// <summary>A kind of hit no red door here accepts, and any plain one does.</summary>
    private static readonly HitKind Beam = new("beam");

    /// <summary>A barrier of five health absorbs a beam, is hurt by one rocket and stays shut, and opens, gone from the room, to a big rocket worth five.</summary>
    [Check]
    public void ABarrierIsWornDownOnlyByTheDamageItAccepts()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier door = PlaceBarrier(world, "Door", 96, 40, new BarrierValues { MaxHealth = 5, DamagedBy = new() { ["rocket"] = 1, ["big rocket"] = 5 } });
        world.Setup();
        Collider part = EntityNode.ColliderOf(door, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");

        // Each hit is taken by the update after it lands, the last hit before then in place of any earlier.
        Expect.Equal(HitResult.Absorbed, door.TakeHit(new Hit(100, HitSide.Player, Beam), part));
        world.Step(1);
        Expect.Equal(HitResult.Hurt, door.TakeHit(new Hit(100, HitSide.Player, Rocket), part));
        world.Step(1);
        Expect.False(door.IsOpen);
        Expect.Equal(HitResult.Destroyed, door.TakeHit(new Hit(100, HitSide.Player, Super), part));
        world.Step(1);
        Expect.True(door.IsOpen);
        Expect.True(world.Room.IsGone("Door"));
    }

    /// <summary>A player who runs at a closed barrier is stopped against it, and runs on past it once it is opened.</summary>
    [Check]
    public void AClosedBarrierBlocksThePlayerAndAnOpenOneDoesNot()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier door = PlaceBarrier(world, "Door", 96, 40, new BarrierValues { AnyHit = 1 });
        world.Setup();

        world.Step(60, GameAction.Right);
        Expect.Equal(Pixels.FromWhole(91), world.Player.Position.X);

        door.Open();
        world.Step(30, GameAction.Right);
        Expect.True(world.Player.Position.X > Pixels.FromWhole(112));
    }

    /// <summary>A barrier held shut until the room has no enemies is sealed and absorbs a hit while one lives, and is destroyed by the same hit once it is dead.</summary>
    [Check]
    public void ABarrierHeldShutCannotBeDamagedUntilItsConditionHolds()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Guard" }, 200, 40);
        Barrier door = PlaceBarrier(world, "Door", 96, 40, new BarrierValues { AnyHit = 1 });
        door.HeldShutBy = new Condition { Kind = ConditionKind.RoomHasNoEnemies };
        world.Setup();
        Collider part = EntityNode.ColliderOf(door, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");

        Expect.True(door.IsSealed);
        Expect.Equal(HitResult.Absorbed, door.TakeHit(new Hit(1, HitSide.Player, Beam), part));

        enemy.Die();
        Expect.False(door.IsSealed);
        Expect.Equal(HitResult.Destroyed, door.TakeHit(new Hit(1, HitSide.Player, Beam), part));
    }

    /// <summary>A red door opened by five rockets records its fact, and in a room entered with the fact it is shut again and opens to one hit of a beam.</summary>
    [Check]
    public void AnOpenedAndRememberedBarrierIsAPlainOneNextTime()
    {
        void Arrange(StandInWorld world, out Barrier door)
        {
            door = PlaceBarrier(world, "Door", 96, 40, new BarrierValues { MaxHealth = 5, DamagedBy = new() { ["rocket"] = 1 } });
            door.RememberedAs = "red door opened";
            door.Remembered = Barrier.RememberedAsWhat.Plain;
        }

        using var first = new StandInWorld(OpenRoom).StartAt(40, 80);
        Arrange(first, out Barrier door);
        first.Setup();
        Collider part = EntityNode.ColliderOf(door, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        for (int hit = 0; hit < 5; hit++)
        {
            door.TakeHit(new Hit(1, HitSide.Player, Rocket), part);
            first.Step(1);
        }

        Expect.True(first.Session.Progress.Has("red door opened"));

        using var second = new StandInWorld(OpenRoom).StartAt(40, 80);
        Arrange(second, out Barrier again);
        second.Session.Progress.Record("red door opened");
        second.Setup();
        Collider againPart = EntityNode.ColliderOf(again, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        Expect.False(again.IsOpen);
        Expect.Equal(HitResult.Destroyed, again.TakeHit(new Hit(1, HitSide.Player, Beam), againPart));
    }

    /// <summary>A door opened before, remembered as a plain one, is not sealed though its condition does not hold, and opens to a beam.</summary>
    [Check]
    public void ABarrierRememberedAsPlainIsHeldShutByNoCondition()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier door = PlaceBarrier(world, "Door", 96, 40, new BarrierValues());
        door.HeldShutBy = new Condition { Kind = ConditionKind.FactRecorded, About = "boss beaten" };
        door.RememberedAs = "grey door opened";
        door.Remembered = Barrier.RememberedAsWhat.Plain;
        world.Session.Progress.Record("grey door opened");
        world.Setup();
        Collider part = EntityNode.ColliderOf(door, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        Expect.False(door.IsOpen);
        Expect.False(door.IsSealed);
        Expect.Equal(HitResult.Destroyed, door.TakeHit(new Hit(1, HitSide.Player, Beam), part));
    }

    /// <summary>A barrier told "open" is open and told "close" is not, at once; told anything else it throws.</summary>
    [Check]
    public void ABarrierToldToOpenAndCloseDoesSo()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier gate = PlaceBarrier(world, "Gate", 96, 40, new BarrierValues());
        world.Setup();
        gate.Triggered("open");
        Expect.True(gate.IsOpen);
        gate.Triggered("close");
        Expect.False(gate.IsOpen);
        Expect.Throws<ArgumentException>(() => gate.Triggered("explode"));
    }

    /// <summary>
    /// A step of a barrier's look that names a sound ("sound:" and the name) asks for it as that step begins, and only
    /// then: a gate told to close is heard shutting at once, by its closing sound, and clanging two updates later, by
    /// the sound its look's second step names.
    /// </summary>
    [Check]
    public void ABarriersLookAsksForTheSoundItsStepNames()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier gate = PlaceBarrier(world, "Gate", 96, 40, new BarrierValues
        {
            CloseSound = "gate_shut",
            Timelines = new()
            {
                ["closing"] = new TimelineData
                {
                    Steps =
                    [
                        new TimelineStepData { Updates = 2 },
                        new TimelineStepData { Updates = 2, Cues = ["sound:gate_clang"] },
                    ],
                },
            },
        });
        world.Setup();
        gate.Triggered("open");
        world.Step(1);
        world.Session.Sounds.TakeAccepted();
        gate.Triggered("close");
        var heard = new List<string>();
        for (int update = 1; update <= 6; update++)
        {
            world.Step(1);
            heard.AddRange(world.Session.Sounds.TakeAccepted().Select(sound => $"{update}:{sound.Sound}"));
        }

        Expect.Equal("1:gate_shut, 3:gate_clang", string.Join(", ", heard));
    }

    /// <summary>
    /// A sound named on the first step of a look a barrier rests in is heard once as the look is taken up, though that
    /// step says how the barrier stands from the moment it is taken up and is then played through.
    /// </summary>
    [Check]
    public void ASoundOnTheFirstStepOfALookABarrierRestsInIsHeardOnce()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        Barrier gate = PlaceBarrier(world, "Gate", 96, 40, new BarrierValues
        {
            Timelines = new()
            {
                ["open"] = new TimelineData
                {
                    Steps = [new TimelineStepData { Updates = 100, Cues = ["sound:gate_hum"] }],
                },
            },
        });
        world.Setup();
        world.Session.Sounds.TakeAccepted();
        gate.Triggered("open");
        var heard = new List<string>();
        for (int update = 1; update <= 6; update++)
        {
            world.Step(1);
            heard.AddRange(world.Session.Sounds.TakeAccepted().Select(sound => $"{update}:{sound.Sound}"));
        }

        Expect.Equal("1:gate_hum", string.Join(", ", heard));
    }

    /// <summary>A rocket tank run into gives five rockets and room for them once, records its fact, and asks for its message.</summary>
    [Check]
    public void AnItemIsCollectedOnceAndRemembered()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("items/tank.json", """
            { "name": "rocket tank", "expands": "rockets", "expands_by": 5, "message": "rocket_tank" }
            """);
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        world.Setup();

        world.Step(60, GameAction.Right);
        Expect.Equal(5, world.Player.Inventory.Capacity("rockets"));
        Expect.Equal(5, world.Player.Inventory.Amount("rockets"));
        Expect.True(world.Session.Progress.Has("tank in open room"));
        Expect.Equal("rocket_tank", world.Session.TakeMessage()?.Message ?? "");
    }

    /// <summary>An item whose fact is recorded is not among the room's objects.</summary>
    [Check]
    public void AnItemAlreadyCollectedIsNotThere()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("items/tank.json", """{ "name": "rocket tank", "expands": "rockets", "expands_by": 5 }""");
        world.Session.Progress.Record("tank in open room");
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        world.Step(1);
        Expect.Equal(0, world.Room.Objects.Count);
    }

    /// <summary>An item in a block's tile is covered until a shot breaks the block, and is then taken by running into it.</summary>
    [Check]
    public void AnItemBehindABlockCannotBeTouchedUntilTheBlockIsGone()
    {
        using var world = new StandInWorld(
            "................", "................", "................", "................", "...S............", "################")
            .StartAt(40, 80);
        world.Assets.With("items/boots.json", """{ "name": "boots", "grants_equipment": "boots" }""");
        var item = world.Place(new Item { Name = "Boots", TypeFile = "items/boots.json", RememberedAs = "boots" }, 56, 72);
        world.Setup();
        Expect.True(item.IsCovered);

        world.Room.Terrain.TakeHit(new Hit(1, HitSide.Player, new HitKind("shot")), new PixelRect(48, 64, 16, 16), atOnce: true);
        Expect.False(item.IsCovered);
        world.Step(30, GameAction.Right);
        Expect.True(world.Player.Inventory.Owns("boots"));
    }

    /// <summary>An energy station takes the player on their second update in it, holds them against a push, fills their energy and lets go, and does not take them again while they are full.</summary>
    [Check]
    public void ARefillStationHoldsThePlayerThenFillsWhatItLists()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Assets.With("objects/refill.json", """{ "refills": ["energy"], "works_when_full": false }""");
        var station = world.Place(new Station
        {
            TakesOnUpdateAfter = true,
            Name = "Refill", DataFile = "objects/refill.json", Kind = Station.Does.Refills, Size = new Vector2I(32, 48),
            WorkUpdates = 10,
        }, 84, 32);
        world.Setup();
        world.Player.Inventory.Lose(Inventory.Energy, 50);

        // It takes one who stands in it on the update after the first they stood there.
        world.Step(1);
        Expect.False(world.Player.State is UsingStationState);
        world.Step(1);
        Expect.True(world.Player.State is UsingStationState);
        world.Step(5, GameAction.Right);
        Expect.Equal(Pixels.FromWhole(100), world.Player.Position.X);

        world.Step(10);
        Expect.Equal(99, world.Player.Inventory.Amount(Inventory.Energy));
        Expect.True(world.Player.State.InControl);

        // Full now, and still standing in it: it does not start again.
        world.Step(5);
        Expect.False(world.Player.State is UsingStationState);
    }

    /// <summary>A station that works when full takes a player with all their energy, and lets them go after its work.</summary>
    [Check]
    public void ARefillStationWhoseDataSaysSoWorksForOneWhoIsFull()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Assets.With("objects/refill.json", """{ "refills": ["energy"], "works_when_full": true }""");
        world.Place(new Station
        {
            TakesOnUpdateAfter = true,
            Name = "Refill", DataFile = "objects/refill.json", Kind = Station.Does.Refills, Size = new Vector2I(32, 48),
            WorkUpdates = 10,
        }, 84, 32);
        world.Setup();

        // Full, and taken all the same on the update after the first the player stood there; it holds them through its
        // work.
        world.Step(2);
        Expect.True(world.Player.State is UsingStationState);
        world.Step(10);
        Expect.True(world.Player.State.InControl);
        Expect.True(world.Player.Inventory.IsFull(Inventory.Energy));
    }

    /// <summary>A station whose data refills a name with a capital, an empty name or one name twice throws as the room is set up.</summary>
    [Check]
    public void ARefillStationsDataMustNameEachAmountOnceAsAnAmountsNameIsWritten()
    {
        foreach (string refills in new[] { "[\"Energy\"]", "[\"\"]", "[\"energy\", \"energy\"]" })
        {
            using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
            world.Assets.With("objects/refill.json", $$"""{ "refills": {{refills}}, "works_when_full": false }""");
            world.Place(new Station
            {
                TakesOnUpdateAfter = true,
                Name = "Refill", DataFile = "objects/refill.json", Kind = Station.Does.Refills,
                Size = new Vector2I(32, 48), WorkUpdates = 10,
            }, 84, 32);
            Expect.Throws<ContentException>(() => world.Setup(), refills);
        }
    }

    /// <summary>A save station with no question, stood in, asks the session for a save whose entry point is the station's name.</summary>
    [Check]
    public void ASaveStationAsksForASaveAtItself()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Place(new Station { TakesOnUpdateAfter = true, Name = "Save", Kind = Station.Does.Saves, Size = new Vector2I(32, 48), WorkUpdates = 3 }, 84, 32);
        world.Step(6);
        (string Room, string EntryPoint)? request = world.Session.TakeSaveRequest();
        Expect.True(request is not null);
        Expect.Equal("Save", request?.EntryPoint ?? "");
    }

    /// <summary>
    /// A station that saves, where the game saves quickly: it asks nothing, and saves as its short hold lets go.
    /// </summary>
    [Check]
    public void ASaveWithNoPromptAsksNothingAndSavesAsItLetsGo()
    {
        using var world = QuickSaveWorld();
        world.Step(2);
        Expect.True(world.Player.State is UsingStationState, "it takes the player without asking");
        Expect.False(world.Session.HasMessageWaiting, "it asks nothing");
        world.Step(4);
        Expect.True(world.Session.TakeSaveRequest() is null, "nothing is saved before its hold ends");
        world.Step(1);
        Expect.Equal("Save", world.Session.TakeSaveRequest()?.EntryPoint ?? "");
        Expect.Equal<NoticeRequest?>(new NoticeRequest("saved", Shows: true), world.Session.TakeNotice());
        Expect.False(world.Session.HasMessageWaiting, "that it saved is a notice, not a message to dismiss");
        Expect.True(world.Player.State.InControl);
    }

    /// <summary>
    /// A press of right, left or jump through a quick save's hold lets the player go, and nothing is saved; standing on
    /// in the station does not take them again, but stepping out and back in does.
    /// </summary>
    [Check]
    public void MovingThroughASaveWithNoPromptSavesNothing()
    {
        foreach (GameAction leaves in new[] { GameAction.Right, GameAction.Left, GameAction.Jump })
        {
            using var world = QuickSaveWorld();
            world.Step(3);
            world.Press(leaves);
            Expect.False(world.Player.State is UsingStationState, $"{leaves.Name} lets the player go");
            world.Step(10);
            Expect.True(world.Session.TakeSaveRequest() is null, $"{leaves.Name}: nothing is saved");
            Expect.True(world.Session.TakeNotice() is null, $"{leaves.Name}: no notice");
        }

        using var again = QuickSaveWorld();
        again.Step(3);
        again.Press(GameAction.Jump);
        again.Step(80);
        Expect.False(again.Player.State is UsingStationState, "landing in it again does not take the player");
        Expect.True(again.Session.TakeSaveRequest() is null, "landing in it again does not save");
        again.Step(25, GameAction.Right);
        // Back far enough that her body reaches over its floor again, which it takes her by.
        again.Step(30, GameAction.Left);
        again.Step(30);
        Expect.Equal("Save", again.Session.TakeSaveRequest()?.EntryPoint ?? "", "stepped out and back in, the player saves");
    }

    /// <summary>
    /// A quick save's notice is put away as the player steps out of the station and back in, and not before.
    /// </summary>
    [Check]
    public void SteppingBackIntoAStationDismissesItsSaveNotice()
    {
        using var world = QuickSaveWorld();
        world.Step(7);
        Expect.Equal<NoticeRequest?>(new NoticeRequest("saved", Shows: true), world.Session.TakeNotice());
        Expect.True(world.Session.TakeSaveRequest() is not null, "it saved");
        world.Step(10);
        Expect.True(world.Session.TakeNotice() is null, "standing on in it keeps the notice");
        world.Step(25, GameAction.Right);
        Expect.True(world.Session.TakeNotice() is null, "stepping out keeps it");
        world.Step(25, GameAction.Left);
        Expect.Equal<NoticeRequest?>(new NoticeRequest("saved", Shows: false), world.Session.TakeNotice());
        Expect.True(world.Session.TakeSaveRequest() is null, "it does not save again");
    }

    /// <summary>
    /// Each ease alone: fast, it still asks and saves as answered, for its fast span; without a prompt, it works its
    /// usual span and saves as that ends; without a pause, it asks, and says it is done in a notice, not a message.
    /// </summary>
    [Check]
    public void EachSaveEaseWorksAlone()
    {
        using (var fast = QuickSaveWorld(SaveEase.Fast))
        {
            fast.Step(2);
            Expect.True(fast.Session.TakeQuestion() is not null, "fast: it asks");
            Expect.False(fast.Player.State is UsingStationState, "fast: it waits for the answer");
        }

        using (var noPrompt = QuickSaveWorld(SaveEase.NoPrompt))
        {
            noPrompt.Step(2 + 5 + 10);
            Expect.True(noPrompt.Session.TakeSaveRequest() is null, "no prompt: it works its usual span, not the fast one");
            noPrompt.Step(50);
            Expect.Equal("Save", noPrompt.Session.TakeSaveRequest()?.EntryPoint ?? "", "no prompt: saved as its usual span ends");
            Expect.True(noPrompt.Session.TakeMessage() is not null, "no prompt alone: its done message is a message");
        }

        foreach (SaveEase ease in new[] { SaveEase.None, SaveEase.NoPause })
        {
            using var world = QuickSaveWorld(ease | SaveEase.NoPrompt | SaveEase.Fast);
            world.Step(7);
            bool notice = world.Session.TakeNotice() is not null, message = world.Session.TakeMessage() is not null;
            Expect.Equal(ease == SaveEase.NoPause, notice, $"{ease}: a notice");
            Expect.Equal(ease != SaveEase.NoPause, message, $"{ease}: a message");
        }
    }

    /// <summary>
    /// A save whose work ends before its usual span cuts its sound short: one left unasked, and one made fast, asked or
    /// not. One that works its usual span lets its sound play out.
    /// </summary>
    [Check]
    public void ASaveEndedShortCutsItsSoundShort()
    {
        using (var left = QuickSaveWorld())
        {
            left.Step(3);
            left.Session.Sounds.TakeAccepted();
            left.Press(GameAction.Right);
            Expect.True(StopAsked(left), "left unasked: its sound is cut");
        }

        using (var fast = QuickSaveWorld(SaveEase.Fast))
        {
            fast.Step(2);
            (fast.Session.TakeQuestion() ?? throw new CheckFailedException("fast: no question")).Answered(true);
            fast.Step(4);
            Expect.False(StopAsked(fast), "fast: its sound plays through its span");
            fast.Step(2);
            Expect.True(StopAsked(fast), "fast and asked: its sound is cut as it is done");
        }

        using var usual = QuickSaveWorld(SaveEase.NoPrompt);
        usual.Step(2 + 50 + 2);
        Expect.Equal("Save", usual.Session.TakeSaveRequest()?.EntryPoint ?? "", "usual: saved");
        Expect.False(StopAsked(usual), "usual: its sound plays out");

        static bool StopAsked(StandInWorld world) => world.Session.Sounds.TakeAccepted().Any(sound => sound.Sound == "stop");
    }

    /// <summary>
    /// A save station run against that asks nothing takes hold of the player as their run meets it: the save lets them
    /// go, and they move again.
    /// </summary>
    [Check]
    public void ARunAgainstSaveWithNoPromptLetsThePlayerGoOnceSaved()
    {
        using var world = RunAgainstSaveWorld();
        for (int update = 0; update < 60 && world.Player.State is not UsingStationState; update++)
            world.Step(1, GameAction.Right);
        Expect.True(world.Player.State is UsingStationState, "running against it takes the player");
        world.Step(30);
        Expect.Equal("Save", world.Session.TakeSaveRequest()?.EntryPoint ?? "", "saved");
        Expect.True(world.Player.State.InControl, "let go once saved");
        float x = world.Player.Position.X.Whole;
        world.Step(20, GameAction.Left);
        Expect.True(world.Player.Position.X.Whole < x, "the player moves again");
    }

    /// <summary>
    /// A no to a save station's question holds while the player stays in it, and stepping out and back in asks again;
    /// where the game has a no hold for the visit, it asks nothing more until its room is entered again.
    /// </summary>
    [Check]
    public void ANoToASaveIsAskedAgainOnceThePlayerStepsOutAndBackIn()
    {
        foreach (SaveEase ease in new[] { SaveEase.None, SaveEase.NoHoldsForVisit })
        {
            using var world = QuickSaveWorld(ease);
            world.Step(2);
            (world.Session.TakeQuestion() ?? throw new CheckFailedException($"{ease}: no question")).Answered(false);
            world.Step(80);
            Expect.True(world.Session.TakeQuestion() is null, $"{ease}: standing on in it asks nothing");
            world.Step(25, GameAction.Right);
            // Back far enough that her body reaches over its floor again, which it takes her by.
            world.Step(30, GameAction.Left);
            world.Step(30);
            Expect.Equal(ease == SaveEase.None, world.Session.TakeQuestion() is not null, $"{ease}: stepping back in asks again");
        }
    }

    /// <summary>
    /// A station takes one who stands in it on the update they stand plainly in it; one that takes on the update after
    /// takes them one update later.
    /// </summary>
    [Check]
    public void AStationTakesOneStandingInItAtOnceOrOnTheUpdateAfterWhereItSaysSo()
    {
        static int UpdatesUntilTaken(bool after)
        {
            using var world = QuickSaveWorld(takesAfter: after);
            for (int updates = 1; updates <= 20; updates++)
            {
                world.Step(1);
                if (world.Player.State is UsingStationState)
                    return updates;
            }

            throw new CheckFailedException($"taking on the update after {after}: never taken");
        }

        Expect.Equal(UpdatesUntilTaken(after: true) - 1, UpdatesUntilTaken(after: false));
    }

    /// <summary>
    /// A save station that asks again after a no does not ask again after a yes: once its save is done, stepping out and
    /// back in asks nothing until its room is entered again.
    /// </summary>
    [Check]
    public void AYesToASaveIsNotAskedAgainOnceThePlayerStepsOutAndBackIn()
    {
        using var world = QuickSaveWorld(SaveEase.None);
        world.Step(2);
        (world.Session.TakeQuestion() ?? throw new CheckFailedException("no question")).Answered(true);
        world.Step(80);
        Expect.True(world.Session.TakeSaveRequest() is not null, "saved");
        world.Step(25, GameAction.Right);
        world.Step(25, GameAction.Left);
        world.Step(30);
        Expect.True(world.Session.TakeQuestion() is null, "stepping back in asks nothing");
    }

    /// <summary>
    /// One who jumps out of a save made unasked has not stepped out while the jump carries them above the station:
    /// landing back in it does not take them again.
    /// </summary>
    [Check]
    public void JumpingOutOfAnUnaskedSaveAndLandingBackInTakesNothing()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Place(new Station
        {
            TakesOnUpdateAfter = true,
            Name = "Save", Kind = Station.Does.Saves, Size = new Vector2I(32, 24), WorkUpdates = 50, AsksFirst = "save?",
        }, 84, 56);
        world.Setup();
        ((StandInDefinition)world.Session.Definition).SaveEase = SaveEase.NoPrompt;
        world.Step(3);
        Expect.True(world.Player.State is UsingStationState, "it takes the player");
        world.Press(GameAction.Jump);
        Expect.False(world.Player.State is UsingStationState, "a press of jump lets the player go");
        world.Step(1);
        world.Press(GameAction.Jump);
        bool above = false;
        for (int update = 0; update < 80; update++)
        {
            world.Step(1, GameAction.Jump);
            above |= world.Player.Position.Y.Whole < 56;
        }

        Expect.True(above, "the jump carries the player above the station");
        world.Step(30);
        Expect.False(world.Player.State is UsingStationState, "landing back in it does not take the player");
        Expect.True(world.Session.TakeSaveRequest() is null, "nothing saved");
    }

    /// <summary>
    /// One who leaves a save made unasked at a station run against, by pressing toward it, is not taken again while
    /// they push on against it; once they have moved off it, running against it takes them again.
    /// </summary>
    [Check]
    public void LeavingAnUnaskedSaveRunAgainstHoldsUntilThePlayerMovesOff()
    {
        using var world = RunAgainstSaveWorld();
        for (int update = 0; update < 60 && world.Player.State is not UsingStationState; update++)
            world.Step(1, GameAction.Right);
        Expect.True(world.Player.State is UsingStationState, "running against it takes the player");
        world.Press(GameAction.Right);
        Expect.False(world.Player.State is UsingStationState, "a press lets the player go");
        world.Step(30, GameAction.Right);
        Expect.False(world.Player.State is UsingStationState, "pushing on against it does not take the player again");
        Expect.True(world.Session.TakeSaveRequest() is null, "nothing saved");
        world.Step(15, GameAction.Left);
        for (int update = 0; update < 60 && world.Player.State is not UsingStationState; update++)
            world.Step(1, GameAction.Right);
        Expect.True(world.Player.State is UsingStationState, "running against it again takes the player");
    }

    /// <summary>
    /// A save station with no question saves as its work begins, as ever, whether or not the game skips questions.
    /// </summary>
    [Check]
    public void ASaveStationWithNoQuestionSavesAsItBeginsWhateverTheGameSkips()
    {
        foreach (SaveEase ease in new[] { SaveEase.None, SaveEase.NoPrompt })
        {
            using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
            world.Place(new Station { TakesOnUpdateAfter = true, Name = "Save", Kind = Station.Does.Saves, Size = new Vector2I(32, 48), WorkUpdates = 50 }, 84, 32);
            world.Setup();
            ((StandInDefinition)world.Session.Definition).SaveEase = ease;
            world.Step(3);
            Expect.Equal("Save", world.Session.TakeSaveRequest()?.EntryPoint ?? "", $"{ease}: saved as it begins");
            world.Press(GameAction.Right);
            Expect.True(world.Player.State is UsingStationState, $"{ease}: a press does not let the player go");
        }
    }

    /// <summary>A room set up with a solid save station to the player's right, used by running against it, in a game whose saves ask nothing.</summary>
    private static StandInWorld RunAgainstSaveWorld()
    {
        var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var station = new Station
        {
            TakesOnUpdateAfter = true,
            Name = "Save", Kind = Station.Does.Saves, HowUsed = Station.Use.RunningAgainst, Size = new Vector2I(16, 48),
            WorkUpdates = 20, AsksFirst = "save?",
        };
        StandInWorld.AddCollider(station, ColliderRole.Solid, new PixelRect(0, 0, 16, 48));
        world.Place(station, 140, 32);
        world.Setup();
        ((StandInDefinition)world.Session.Definition).SaveEase = SaveEase.NoPrompt;
        return world;
    }

    private static StandInWorld QuickSaveWorld(SaveEase ease = SaveEase.Fast | SaveEase.NoPrompt | SaveEase.NoPause, bool takesAfter = true)
    {
        var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Place(new Station
        {
            TakesOnUpdateAfter = takesAfter,
            Name = "Save", Kind = Station.Does.Saves, Size = new Vector2I(32, 48), WorkUpdates = 50, FastSaveUpdates = 5,
            AsksFirst = "save?", DoneMessage = "saved", StartSound = "saving", StopSound = "stop",
        }, 84, 32);
        world.Setup();
        ((StandInDefinition)world.Session.Definition).SaveEase = ease;
        return world;
    }

    /// <summary>
    /// A station that pauses the game after its work: where the game shows that its work is done, it asks for its message and
    /// its pause on the update its work ends; where the game does not, for no message, and for its pause after a wait of its own.
    /// </summary>
    [Check]
    public void AStationWhoseDoneMessageIsNotShownWaitsBeforeItPauses()
    {
        foreach (bool shown in new[] { true, false })
        {
            using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
            world.Assets.With("objects/refill.json", """{ "refills": ["energy"], "works_when_full": true }""");
            var station = world.Place(new Station
            {
                TakesOnUpdateAfter = true,
                Name = "Refill", DataFile = "objects/refill.json", Kind = Station.Does.Refills, Size = new Vector2I(32, 48),
                WorkUpdates = 10, DoneMessage = "refilled", PausesAfter = true, PauseWaitUpdates = 7,
            }, 84, 32);
            world.Setup();
            ((StandInDefinition)world.Session.Definition).DoneMessagesShow = shown;
            Expect.True(station.WorkDone is null, "at rest it shows no work");
            world.Step(2);
            for (int update = 0; update < 9; update++)
            {
                float before = station.WorkDone ?? throw new CheckFailedException("At work it shows none.");
                world.Step(1);
                Expect.True(station.WorkDone > before && station.WorkDone < 1, $"its work goes on, at {station.WorkDone}");
            }

            world.StepRoom(GameInput.None);
            Expect.Equal(1f, station.WorkDone ?? 0);
            Expect.Equal(shown, world.Session.TakeMessage() is not null);
            int waited = 0;
            while (world.Session.TakePauseRequest() is null)
            {
                Expect.True(world.Player.State is UsingStationState, "it keeps hold of the player until the pause");
                Expect.True(++waited <= 7, "it asks for its pause");
                world.StepRoom(GameInput.None);
            }

            Expect.Equal(shown ? 0 : 7, waited);
        }
    }

    /// <summary>A spawner of at most two has two enemies out after time for four, and two again some updates after one is killed.</summary>
    [Check]
    public void ASpawnerKeepsUpToItsLimitAliveAndReplacesTheDead()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        var spawner = world.Place(new StandInSpawner { Name = "Pipe", IntervalUpdates = 5, MaxAlive = 2 }, 200, 40);
        world.Setup();

        world.Step(20);
        Expect.Equal(2, world.Room.Enemies.Count);
        Expect.Equal(2, spawner.AliveCount);

        world.Room.Enemies[0].Die();
        world.Step(10);
        Expect.Equal(2, world.Room.Enemies.Count);
    }

    /// <summary>A player who runs into spikes of twenty damage has lost twenty energy, once, by thirty updates.</summary>
    [Check]
    public void AHazardHurtsThePlayerWhoTouchesIt()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("objects/spikes.json", new HazardValues { HitDamage = 20 }.Serialize());
        world.Place(new Hazard { Name = "Spikes", Size = new Vector2I(16, 16), DataFile = "objects/spikes.json" }, 70, 64);
        world.Setup();
        world.Step(30, GameAction.Right);
        Expect.Equal(79, world.Player.Inventory.Amount(Inventory.Energy));
    }

    /// <summary>A boss sleeps and does nothing until the player walks into its encounter; its death finishes the encounter and records its fact, which unseals the door that waits for it.</summary>
    [Check]
    public void ABossEncounterWakesTheBossAndRecordsItsDefeat()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        var boss = world.Place(new StandInEnemy { Name = "Boss" }, 220, 40);
        var door = PlaceBarrier(world, "Exit", 16, 40, new BarrierValues { AnyHit = 1 });
        door.HeldShutBy = new Condition { Kind = ConditionKind.FactRecorded, About = "boss beaten" };
        var encounter = world.Place(new BossEncounter
        {
            Name = "Fight", Boss = new NodePath("../Boss"), RememberedAs = "boss beaten", Size = new Vector2I(64, 96),
        }, 100, 0);
        world.Setup();

        world.Step(5);
        Expect.True(boss.IsAsleep);
        Expect.Equal(0, boss.UpdatesBehaved);
        Expect.True(door.IsSealed);

        world.Step(40, GameAction.Right);
        Expect.True(encounter.HasStarted);
        Expect.False(boss.IsAsleep);

        boss.Die();
        world.Step(2);
        Expect.True(encounter.IsFinished);
        Expect.True(world.Session.Progress.Has("boss beaten"));
        Expect.False(door.IsSealed);
    }

    /// <summary>
    /// Places a barrier named <paramref name="name"/>, 16 pixels wide and 40 high with its top-left at the given pixel, whose
    /// data file, written now, gives it <paramref name="values"/>.
    /// </summary>
    /// <param name="world">The world, not set up yet.</param>
    /// <param name="name">The barrier's name, which its data file is named for too.</param>
    /// <param name="x">Its left edge, in the room's pixels.</param>
    /// <param name="y">Its top edge.</param>
    /// <param name="values">What opens it and how it looks and sounds, written to its file.</param>
    private static Barrier PlaceBarrier(StandInWorld world, string name, int x, int y, BarrierValues values)
    {
        string file = $"objects/{name.ToLowerInvariant()}.json";
        world.Assets.With(file, values.Serialize());
        var barrier = new Barrier { Name = name, DataFile = file };
        StandInWorld.AddCollider(barrier, ColliderRole.Solid, new PixelRect(0, 0, 16, 40));
        StandInWorld.AddCollider(barrier, ColliderRole.Hurtbox, new PixelRect(0, 0, 16, 40));
        return world.Place(barrier, x, y);
    }
}
