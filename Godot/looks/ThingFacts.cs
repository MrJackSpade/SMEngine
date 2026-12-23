using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What a look is told of a thing something happened to (#5311), as it was then, since it may be gone or changed by the time
/// a look is told: an enemy frozen or thawed, an item or a drop taken, or the thing a cue of the game's was shown of; and
/// what a look sees of an item lying in the open as it asks (<see cref="SeenRoom"/>).
/// </summary>
/// <param name="Body">The rectangle of its body, or of the room it takes up, as it was; nil for one with none.</param>
/// <param name="Colours">The colours of the pictures it showed, each picture's most used first, one picture after another (<see cref="LookColour.OfShown"/>); none where it showed none.</param>
[ModRecord("thing")]
public sealed record ThingFacts(LookRect? Body, IReadOnlyList<LookColour> Colours);
