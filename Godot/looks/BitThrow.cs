using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What a look's throw of one bit gives of its own, in place of its kind's (#5311): each left out is as its kind has it.
/// </summary>
/// <param name="Colours">The colours it cools through, first to last, in place of its kind's palette: the colours of what it came from.</param>
/// <param name="Size">How big it is as it is thrown, in whole pixels.</param>
/// <param name="Life">How many updates it lives.</param>
/// <param name="Wait">How many updates it waits, unseen and still, before it is thrown.</param>
/// <param name="Sway">How many pixels it sways to either side as it goes, back and forth.</param>
/// <param name="Tag">A name of the look's own choosing to take it back by (<c>self:take_back</c>): the bits of a thing that are to become another, as a death's become the drop it leaves.</param>
[ModRecord("throw")]
public sealed record BitThrow(IReadOnlyList<LookColour>? Colours, double? Size, int? Life, int? Wait, double? Sway, string? Tag);
