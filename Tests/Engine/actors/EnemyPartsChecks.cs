using Engine.Actors;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of an enemy's named parts: each on a timeline of its own, stepped by the enemy, its cues the enemy's with the part's name.</summary>
public sealed class EnemyPartsChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private const string Parted = """
        {
          "health": 100, "contact_damage": 0,
          "timelines": {
            "wag": { "steps": [ { "picture": "", "updates": 2, "cues": ["wagged"] }, { "picture": "", "updates": 2, "cues": ["back"] } ], "loops_to": 0 },
            "nod": { "steps": [ { "picture": "", "updates": 3, "cues": ["nodded"] } ] },
            "snap": { "steps": [ { "picture": "", "updates": 2, "cues": ["drop", "never"] }, { "picture": "", "updates": 2, "cues": ["later"] } ], "loops_to": 0 }
          }
        }
        """;

    [Check]
    public void EachPartPlaysItsOwnTimelineAndItsCuesComeWithItsName()
    {
        using var world = WorldWith(out PartedEnemy enemy);
        enemy.Begin("Tail", "wag");
        enemy.Begin("Head", "nod");
        world.Step(3);

        Expect.True(enemy.Cues.SequenceEqual(["Tail:wagged", "Head:nodded", "Tail:back"]), string.Join(", ", enemy.Cues));
        Expect.Equal("wag", enemy.Plays("Tail"));
        Expect.False(enemy.Over("Tail"));

        world.Step(3);
        Expect.True(enemy.Over("Head"));
    }

    [Check]
    public void APartBegunOnTheTimelineItPlaysGoesOnUnlessItIsToStartAgain()
    {
        using var world = WorldWith(out PartedEnemy enemy);
        enemy.Begin("Tail", "wag");
        world.Step(1);
        enemy.Begin("Tail", "wag");
        world.Step(2);
        Expect.True(enemy.Cues.SequenceEqual(["Tail:wagged", "Tail:back"]), string.Join(", ", enemy.Cues));

        enemy.Begin("Tail", "wag", restart: true);
        world.Step(1);
        Expect.Equal("Tail:wagged", enemy.Cues[^1]);
        Expect.Equal(2, enemy.Begun.Count);
    }

    [Check]
    public void AStoppedPartPlaysNothingAndGivesNoMoreCues()
    {
        using var world = WorldWith(out PartedEnemy enemy);
        enemy.Begin("Tail", "wag");
        world.Step(1);
        enemy.Stop("Tail");
        world.Step(4);

        Expect.Equal(1, enemy.Cues.Count);
        Expect.Equal("", enemy.Plays("Tail"));
        Expect.True(enemy.Over("Tail"));
    }

    [Check]
    public void ACueThatDropsTheRestOfItsStepIsTheLastOfThatStep()
    {
        using var world = WorldWith(out PartedEnemy enemy);
        enemy.Begin("Jaw", "snap");
        world.Step(3);
        Expect.True(enemy.Cues.SequenceEqual(["Jaw:drop", "Jaw:later"]), string.Join(", ", enemy.Cues));
    }

    [Check]
    public void APartStandsStillWhileItsEnemyIsFrozen()
    {
        using var world = WorldWith(out PartedEnemy enemy);
        enemy.Begin("Tail", "wag");
        world.Step(1);
        enemy.BeginStatus(Enemy.Frozen, 500);
        world.Step(4);
        Expect.Equal(1, enemy.Cues.Count);
    }

    private static StandInWorld WorldWith(out PartedEnemy enemy)
    {
        var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        world.Assets.With("parted.json", Parted);
        enemy = world.Place(new PartedEnemy { Name = "Enemy", DataFile = "parted.json" }, 120, 72);
        world.Setup();
        return world;
    }
}

/// <summary>A stand-in enemy with parts, which it steps on every update it behaves, and whose cues it keeps with the part's name.</summary>
public partial class PartedEnemy : StandInEnemy
{
    /// <summary>The cues its parts' timelines have given it, each after its part's name and a colon, in order.</summary>
    public List<string> Cues { get; } = [];

    /// <summary>The parts begun on a timeline, each with the timeline's name, in order.</summary>
    public List<string> Begun { get; } = [];

    /// <summary>Begins <paramref name="part"/> on <paramref name="timeline"/>.</summary>
    public void Begin(string part, string timeline, bool restart = false) => PlayPart(part, timeline, restart);

    /// <summary>Stops <paramref name="part"/>.</summary>
    public void Stop(string part) => StopPart(part);

    /// <summary>The timeline <paramref name="part"/> plays.</summary>
    public string Plays(string part) => PartPlaying(part);

    /// <summary>Whether <paramref name="part"/> has played to its end.</summary>
    public bool Over(string part) => PartIsOver(part);

    /// <inheritdoc/>
    protected override void Behave()
    {
        base.Behave();
        StepParts();
    }

    /// <inheritdoc/>
    protected override void OnPartPlayed(string part, string timeline) => Begun.Add($"{part}:{timeline}");

    /// <inheritdoc/>
    protected override void OnPartCue(string part, string cue)
    {
        Cues.Add($"{part}:{cue}");
        if (cue == "drop")
            DropPartCuesLeft();
    }
}
