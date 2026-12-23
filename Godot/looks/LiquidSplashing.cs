using Engine.Mods;

namespace Engine.Looks;

/// <summary>How a room's liquid is thrown up, as a look sees it (<see cref="SeenLiquid"/>, #5478).</summary>
/// <param name="Crown">How tall a splash's crown stands, as a share of water's.</param>
/// <param name="Drops">How many drops a splash throws, as a share of water's.</param>
/// <param name="Jets">Whether a plunge throws up a jet.</param>
/// <param name="Cools">Whether its drops are big and cool as they fall.</param>
[ModRecord("liquid_splashing")]
public sealed record LiquidSplashing(double Crown, double Drops, bool Jets, bool Cools);
