using Engine.Actors;
using Engine.Shared;

namespace Engine.Input;

/// <summary>
/// What a control scheme is given of the player it controls (#5254): what it settles the player's intents by, beside the
/// inputs and the player's configuration. The game gives it (<see cref="Core.GameDefinition.SituationOf"/>), as the
/// player stands when it is asked: as the update's input is read, for the scheme's own answer
/// (<see cref="ControlScheme.Step"/>), and as the player's update begins, for what the scheme settles of it
/// (<see cref="ControlScheme.Settle"/>).
/// </summary>
/// <remarks>
/// It holds what any player has. A game whose schemes settle by more of its own player gives them a record of its own,
/// derived from this one, which its schemes read as theirs.
/// </remarks>
public record SchemeSituation
{
    /// <summary>No player to control: before play, or with no one in it.</summary>
    public static SchemeSituation None { get; } = new();

    /// <summary>The player's state; none with no player.</summary>
    public PlayerState? State { get; init; }

    /// <summary>The player's form (<see cref="Player.Standing"/>, <see cref="Player.Crawling"/> and the rest).</summary>
    public string Form { get; init; } = "";

    /// <summary>The way the player aims.</summary>
    public Aim Aim { get; init; }

    /// <summary>The way the player faces.</summary>
    public Facing Facing { get; init; }

    /// <summary>Whether the player is on the ground.</summary>
    public bool OnGround { get; init; }

    /// <summary>Whether the player is in another's hands, held by something that moves them.</summary>
    public bool InAnothersHands { get; init; }
}
