using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World.Objects;

namespace Engine.Tests.Core;

/// <summary>Checks of a difficulty read from data, of the common figures, and of an item's message for its first taking.</summary>
public sealed class DifficultyChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private const string Hard = """
        { "difficulties": { "hard": {
            "fact": "hard",
            "damage_taken": { "times": 2 },
            "damage_dealt": { "times": 1, "over": 2, "rounds_up": true },
            "damage_dealt_by": ["shot"],
            "drops": { "energy": { "times": 0 }, "rockets": { "times": 1, "over": 2 } } } } }
        """;

    [Check]
    public void ADifficultyScalesDamageAndDropsAsItsDataSays()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("difficulties.json", Hard);
        world.Assets.With("pickups/energy.json", """{ "name": "energy", "adds_to": "energy", "quantity": 5, "lasts_updates": 5 }""");
        world.Assets.With("pickups/rocket.json", """{ "name": "rocket", "adds_to": "rockets", "quantity": 5, "lasts_updates": 5 }""");
        world.Assets.With("pickups/bomb.json", """{ "name": "bomb", "adds_to": "bombs", "quantity": 5, "lasts_updates": 5 }""");
        Difficulty hard = Difficulty.Read(world.Session.Content, "difficulties.json").Single();
        PickupType Drop(string name) => PickupType.Read(world.Session.Content, $"pickups/{name}.json");

        Expect.Equal("hard", hard.Fact);
        Expect.Equal(60, hard.Taken(30));
        Expect.Equal(2, hard.Dealt(new Hit(3, HitSide.Player, new HitKind("shot"))));
        Expect.Equal(3, hard.Dealt(new Hit(3, HitSide.Player, new HitKind("kick"))));
        Expect.Equal(3, hard.Dealt(new Hit(3, HitSide.Enemies, new HitKind("shot"))));
        Expect.True(hard.Left(Drop("energy")) is null);
        Expect.Equal(2, hard.Left(Drop("rocket"))?.Quantity ?? -1);
        PickupType bomb = Drop("bomb");
        Expect.True(ReferenceEquals(bomb, hard.Left(bomb)));
    }

    [Check]
    public void AGameIsOnTheDifficultyWhoseFactItRecorded()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("difficulties.json", Hard);
        world.Session.Definition.DifficultiesFile = "difficulties.json";
        GameSession session = world.Session;
        var shot = new Hit(3, HitSide.Player, new HitKind("shot"));

        Expect.True(session.Definition.DifficultyOf(session) is null);
        Expect.Equal(3, session.Definition.DamageToEnemies(session, shot));
        session.Progress.Record("hard");
        Expect.Equal("hard", session.Definition.DifficultyOf(session)?.Name ?? "");
        Expect.Equal(2, session.Definition.DamageToEnemies(session, shot));
    }

    [Check]
    public void TheCommonFiguresAreTheItemsFoundAndTheTimePlayed()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);

        IReadOnlyDictionary<string, string> figures = Figures.Of(world.Session, new TimeSpan(1, 2, 3));

        Expect.Equal("01", figures[Figures.PlayHours]);
        Expect.Equal("02", figures[Figures.PlayMinutes]);
        Expect.Equal("03", figures[Figures.PlaySeconds]);
        Expect.True(figures.ContainsKey(Figures.ItemsFoundPercent));
    }

    /// <summary>The share is written with its hundreds though there are none, and its tenths as the places found give them.</summary>
    [Check]
    public void TheShareOfItemsFoundIsWrittenInThreeFiguresAndATenth()
    {
        Expect.Equal("000.0", Figures.Share(0, 100));
        Expect.Equal("007.0", Figures.Share(7, 100));
        Expect.Equal("100.0", Figures.Share(100, 100));
        Expect.Equal("033.3", Figures.Share(1, 3));
    }

    [Check]
    public void AnItemShowsItsFirstMessageTheFirstTimeOneOfItsTypeIsTaken()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("items/tank.json", """
            { "name": "rocket tank", "expands": "rockets", "expands_by": 5, "message": "rocket_tank", "first_message": "rocket_tank_first" }
            """);
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "first tank" }, 100, 72);
        world.Place(new Item { Name = "Tank2", TypeFile = "items/tank.json", RememberedAs = "second tank" }, 180, 72);
        world.Setup();

        world.Step(60, GameAction.Right);
        Expect.Equal("rocket_tank_first", world.Session.TakeMessage()?.Message ?? "");
        world.Step(120, GameAction.Right);
        Expect.Equal("rocket_tank", world.Session.TakeMessage()?.Message ?? "");
    }
}
