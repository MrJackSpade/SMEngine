using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// A body at a room's liquid, the player's or an enemy's near its surface, as a look sees it (<see cref="SeenLiquid"/>, #5478): where it
/// lies in the liquid now, and where it lay as the frame before was drawn.
/// </summary>
/// <param name="X">How far across the room its middle is.</param>
/// <param name="Reach">How far it reaches to each side of its middle.</param>
/// <param name="Under">How much of its height lies under the surface.</param>
/// <param name="Deep">How far its top lies under the surface; nought while it does not.</param>
/// <param name="XWas">How far across the room its middle was as the frame before was drawn.</param>
/// <param name="ReachWas">How far it reached to each side of its middle then.</param>
/// <param name="UnderWas">How much of its height lay under the surface then.</param>
[ModRecord("liquid_body")]
public sealed record LiquidBody(double X, double Reach, double Under, double Deep, double XWas, double ReachWas, double UnderWas);
