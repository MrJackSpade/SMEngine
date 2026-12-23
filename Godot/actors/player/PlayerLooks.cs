using Engine.Shared;

namespace Engine.Actors;

/// <summary>A state of a game's own that says which of the player's looks shows it.</summary>
public interface IPlayerLook
{
    /// <summary>The name of the look: the first part of the name of the timeline that shows the state.</summary>
    string Look { get; }
}

/// <summary>
/// The names of the ways a player looks, one for each thing they can be doing, and the timeline that shows a look.
/// </summary>
/// <remarks>
/// A timeline is named for the look, then the way faced, then how the weapon is held: "standing_right_up". Where
/// there is none of the whole name, the one without the hold is used, and failing that the one of the look alone. A
/// game may have others stand in a timeline's stead, named with something after it ("_low"), which are tried before it
/// and never take the place of a more exact one. As the look changes, a timeline named for both looks and the way
/// faced is played once between them where there is one: "falling_to_standing_right".
/// </remarks>
public static class PlayerLooks
{
    /// <summary>The look of <paramref name="state"/>, or of the form <paramref name="player"/> is in where it is none of the states every player has.</summary>
    /// <param name="player">The player.</param>
    /// <param name="state">What they are doing, or were, or are to do.</param>
    public static string Of(Player player, PlayerState state)
    {
        ArgumentNullException.ThrowIfNull(player);
        return OfState(state, another => Of(player, another)) ?? (player.Form == Player.Crawling ? "crawling" : "standing");
    }

    /// <summary>
    /// The look of <paramref name="state"/> where it is one of the states every player has, or says its own
    /// (<see cref="IPlayerLook"/>): a change of posture has the look of what it leads to, and a player held that of
    /// what they were doing. Null for any other, which the game names.
    /// </summary>
    /// <param name="state">What the player is doing, or was, or is to do.</param>
    /// <param name="ofAnother">The look of another state, as the game names it: what a change leads to, what one held was doing.</param>
    public static string? OfState(PlayerState state, Func<PlayerState, string> ofAnother)
    {
        ArgumentNullException.ThrowIfNull(ofAnother);
        return state switch
        {
            IPlayerLook own => own.Look,
            ChangingPostureState changing => ofAnother(changing.Then),
            TurningState { Crouched: true } => "crouching",
            StandingState => "standing",
            RunningState => "running",
            TurningState => "turning",
            CrouchingState => "crouching",
            JumpingState => "jumping",
            AirTurningState turning => turning.FromJump ? "air_turning_jump" : "air_turning_fall",
            FallingState => "falling",
            WallJumpingState => "wall_jumping",
            CrawlingState => "crawling",
            KnockedBackState => "knocked_back",
            DyingState => "dying",
            HeldState held => ofAnother(held.Was),
            _ => null,
        };
    }

    /// <summary>The name of the timeline that shows <paramref name="look"/>, or empty when <paramref name="timelines"/> has none for it.</summary>
    /// <param name="timelines">The player's timelines.</param>
    /// <param name="look">The look.</param>
    /// <param name="facing">The word of the way faced.</param>
    /// <param name="hold">The name of how the weapon is held: the aim's, or the game's own.</param>
    /// <param name="inItsStead">What is written after a timeline's name for one that stands in its stead now, the first that is there being taken; none for no such.</param>
    public static string TimelineFor(TimelineSet timelines, string look, string facing, string hold, IReadOnlyList<string> inItsStead)
    {
        ArgumentNullException.ThrowIfNull(timelines);
        ArgumentNullException.ThrowIfNull(inItsStead);
        foreach (string name in (string[])[$"{look}_{facing}_{hold}", $"{look}_{facing}", look])
        {
            foreach (string after in inItsStead)
            {
                if (timelines.Has(name + after))
                    return name + after;
            }

            if (timelines.Has(name))
                return name;
        }

        return "";
    }

    /// <summary>
    /// The name of the timeline passed through as the look changes from <paramref name="from"/> to <paramref name="to"/>,
    /// or null where <paramref name="timelines"/> has none: the one for how the weapon is <paramref name="held"/> as it
    /// changes, where there is one, before the plain one.
    /// </summary>
    /// <param name="timelines">The player's timelines.</param>
    /// <param name="from">The look left; empty for none, from which nothing is passed through.</param>
    /// <param name="to">The look taken up.</param>
    /// <param name="facing">The word of the way faced.</param>
    /// <param name="held">How the weapon is held as it changes; empty for at rest.</param>
    public static string? Passing(TimelineSet timelines, string from, string to, string facing, string held)
    {
        ArgumentNullException.ThrowIfNull(timelines);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(held);
        string passing = $"{from}_to_{to}_{facing}";
        if (held.Length > 0 && timelines.Has($"{passing}_{held}"))
            passing = $"{passing}_{held}";
        return from.Length > 0 && timelines.Has(passing) ? passing : null;
    }
}
