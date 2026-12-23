namespace Engine.Mods;

/// <summary>
/// What a file of a mod's code is run for, which says which of the mod's files it may be and what the game offers it. Code
/// of each is kept apart from the others': a control scheme's goes by nothing of play, and a look's sees play and cannot
/// touch it (#5311).
/// </summary>
public enum ModCodeFor
{
    /// <summary>Code that plays: an enemy's, a thing's, a sequence's, a state's, an answer to a decision or a moment.</summary>
    Play,

    /// <summary>A control scheme's, in <c>controls/</c>, which nothing else of the mod may use.</summary>
    Controls,

    /// <summary>
    /// A look's, in <c>looks/</c>, run in a state of the code of its own, which requires nothing outside <c>looks/</c> and is
    /// offered only what a look may do (<see cref="ModKindAttribute.ForLooks"/>).
    /// </summary>
    Looks,
}
