using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of an enemy's timelines reacting: going to another where a condition holds, and breaking off for one and coming back.</summary>
public sealed class TimelineReactionChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private const string Reacting = """
        {
          "health": 100, "contact_damage": 0,
          "timelines": {
            "patrol": { "steps": [ { "picture": "", "updates": 2, "cues": ["step"] }, { "picture": "", "updates": 2, "cues": ["branch:near:attack"] } ], "loops_to": 0 },
            "attack": { "steps": [ { "picture": "", "updates": 3, "cues": ["strike"] } ], "loops_to": 0 },
            "walk": { "steps": [
              { "picture": "", "updates": 2, "cues": ["one"] },
              { "picture": "", "updates": 2, "cues": ["interrupt:near:glance", "two"] },
              { "picture": "", "updates": 2, "cues": ["three"] } ], "loops_to": 0 },
            "glance": { "steps": [ { "picture": "", "updates": 3, "cues": ["glance"] } ] },
            "lost": { "steps": [ { "picture": "", "updates": 2, "cues": ["branch:hungry:attack"] } ], "loops_to": 0 }
          }
        }
        """;

    [Check]
    public void ATimelineGoesToAnotherOnlyWhereItsConditionHolds()
    {
        using var world = WorldWith(out ReactingEnemy enemy);
        enemy.Start("patrol");
        world.Step(12);
        Expect.Equal("patrol", enemy.Showing);
        Expect.False(enemy.Cues.Contains("strike"));

        enemy.Near = true;
        world.Step(6);
        Expect.Equal("attack", enemy.Showing);
        Expect.True(enemy.Cues.Contains("strike"));
    }

    [Check]
    public void ATimelineBrokenOffIsComeBackToJustPastWhereItWasLeft()
    {
        using var world = WorldWith(out ReactingEnemy enemy);
        enemy.Near = true;
        enemy.Start("walk");
        world.Step(9);

        // The walk's second step breaks off for the glance; the glance over, the walk goes on with the rest of that step.
        Expect.True(enemy.Cues.Take(4).SequenceEqual(["one", "glance", "two", "three"]), string.Join(", ", enemy.Cues));
        Expect.Equal("walk", enemy.Showing);
    }

    [Check]
    public void AConditionTheEnemyDoesNotKnowIsAnError()
    {
        using var world = WorldWith(out ReactingEnemy enemy);
        enemy.Start("lost");
        Expect.Throws<InvalidOperationException>(() => world.Step(4));
    }

    private static StandInWorld WorldWith(out ReactingEnemy enemy)
    {
        var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        world.Assets.With("reacting.json", Reacting);
        enemy = world.Place(new ReactingEnemy { Name = "Enemy", DataFile = "reacting.json" }, 120, 72);
        world.Setup();
        return world;
    }
}

/// <summary>A stand-in enemy that answers one condition, "near", as a check sets it, and keeps the cues it is given.</summary>
public partial class ReactingEnemy : StandInEnemy
{
    /// <summary>What it answers when a timeline asks whether "near" holds.</summary>
    public bool Near { get; set; }

    /// <summary>The cues its timelines have given it, in order.</summary>
    public List<string> Cues { get; } = [];

    /// <summary>The timeline it shows.</summary>
    public string Showing => Playing;

    /// <summary>Plays <paramref name="timeline"/> from its start.</summary>
    public void Start(string timeline) => Play(timeline, restart: true);

    /// <inheritdoc/>
    protected override bool ConditionHolds(string condition) => condition == "near" ? Near : base.ConditionHolds(condition);

    /// <inheritdoc/>
    protected override void OnCue(string cue) => Cues.Add(cue);
}
