using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// Something a splash of a room's liquid threw up, on its way back down to the surface, as a look sees it (<see cref="SeenLiquid"/>, #5478): one
/// of its drops, or the jet of a plunge and the drop its top breaks off as.
/// </summary>
/// <param name="X">Where along the surface it lands.</param>
/// <param name="Lands">The update of the look clock it lands on, as <c>self:updates()</c> counts them.</param>
/// <param name="Weight">How heavily it lands, from nought to one: a jet the heaviest, a small drop the lightest.</param>
[ModRecord("liquid_drop")]
public sealed record LiquidDrop(double X, long Lands, double Weight);
