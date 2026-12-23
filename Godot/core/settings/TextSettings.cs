namespace Engine.Settings;

/// <summary>
/// The words a game is shown in, as any game has them. The section of the configuration named for it. A game with
/// settings of its words of its own keeps them in a record made from this one, which is bound from the same section.
/// </summary>
public record TextSettings
{
    /// <summary>
    /// The LANGUAGE of the game's words (#4460): the name of its file of words, one of the files of the languages folder
    /// (#4834); none while the player has chosen none, and the game's own first language is shown.
    /// </summary>
    public string? Language { get; init; }
}
