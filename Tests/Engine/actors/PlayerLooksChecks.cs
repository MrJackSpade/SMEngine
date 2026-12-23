using Engine.Actors;
using Engine.Shared;
using Engine.Values;

namespace Engine.Tests.Actors;

/// <summary>Checks of which timeline shows a player's look (<see cref="PlayerLooks"/>).</summary>
public sealed class PlayerLooksChecks
{
    /// <summary>A set of timelines of the names given, each of one step.</summary>
    private static TimelineSet Named(params string[] names) => TimelineSet.From(
        "player.json", names.ToDictionary(name => name, _ => new TimelineData { Steps = [new TimelineStepData { Updates = 1 }] }));

    /// <summary>The most exact timeline there is shows a look: with the hold, then with the facing, then the look's own.</summary>
    [Check]
    public void TheMostExactTimelineShowsALook()
    {
        TimelineSet timelines = Named("standing", "standing_right", "standing_right_up", "running");
        Expect.Equal("standing_right_up", PlayerLooks.TimelineFor(timelines, "standing", "right", "up", []));
        Expect.Equal("standing_right", PlayerLooks.TimelineFor(timelines, "standing", "right", "down", []));
        Expect.Equal("standing", PlayerLooks.TimelineFor(timelines, "standing", "left", "up", []));
        Expect.Equal("running", PlayerLooks.TimelineFor(timelines, "running", "left", "forward", []));
        Expect.Equal("", PlayerLooks.TimelineFor(timelines, "falling", "left", "forward", []));
    }

    /// <summary>One in a timeline's stead is taken before it, the first there is, and never in place of a more exact one.</summary>
    [Check]
    public void OneInItsSteadNeverTakesThePlaceOfAMoreExactTimeline()
    {
        TimelineSet timelines = Named("standing", "standing_low", "standing_tired", "standing_right_up");
        Expect.Equal("standing_low", PlayerLooks.TimelineFor(timelines, "standing", "left", "forward", ["_low", "_tired"]));
        Expect.Equal("standing_tired", PlayerLooks.TimelineFor(timelines, "standing", "left", "forward", ["_hurt", "_tired"]));
        Expect.Equal("standing_right_up", PlayerLooks.TimelineFor(timelines, "standing", "right", "up", ["_low"]));
    }

    /// <summary>A change of look passes through the timeline named for both, its own for how the weapon is held where there is one, and from no look through none.</summary>
    [Check]
    public void AChangeOfLookPassesThroughTheTimelineNamedForBoth()
    {
        TimelineSet timelines = Named("falling_to_standing_right", "falling_to_standing_right_firing", "falling_to_standing_left");
        Expect.Equal("falling_to_standing_right", PlayerLooks.Passing(timelines, "falling", "standing", "right", ""));
        Expect.Equal("falling_to_standing_right_firing", PlayerLooks.Passing(timelines, "falling", "standing", "right", "firing"));
        Expect.Equal("falling_to_standing_left", PlayerLooks.Passing(timelines, "falling", "standing", "left", "firing"));
        Expect.Equal(null, PlayerLooks.Passing(timelines, "jumping", "standing", "right", ""));
        Expect.Equal(null, PlayerLooks.Passing(Named("_to_standing_right"), "", "standing", "right", ""));
    }

    /// <summary>Each state every player has is a look, and one that says its own has that.</summary>
    [Check]
    public void AStateIsALook()
    {
        Expect.Equal("standing", PlayerLooks.OfState(new StandingState(), _ => "other"));
        Expect.Equal("running", PlayerLooks.OfState(new RunningState(), _ => "other"));
        Expect.Equal("falling", PlayerLooks.OfState(new FallingState(), _ => "other"));
        Expect.Equal("other", PlayerLooks.OfState(new HeldState(new StandingState()), _ => "other"));
        Expect.Equal("waving", PlayerLooks.OfState(new Waving(), _ => "other"));
        Expect.Equal(null, PlayerLooks.OfState(new Unnamed(), _ => "other"));
    }

    /// <summary>A state of a game's own that says its look.</summary>
    private sealed class Waving : PlayerState, IPlayerLook
    {
        /// <inheritdoc/>
        public string Look => "waving";

        /// <inheritdoc/>
        public override PlayerState? Move(Player owner) => null;
    }

    /// <summary>A state of a game's own that says none.</summary>
    private sealed class Unnamed : PlayerState
    {
        /// <inheritdoc/>
        public override PlayerState? Move(Player owner) => null;
    }
}
