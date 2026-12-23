using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What a look is told of the player's feet crossing the room's liquid (<see cref="LookSignals.PlayerEnteredLiquid"/>,
/// <see cref="LookSignals.PlayerLeftLiquid"/>, #5311).
/// </summary>
/// <param name="Kind">The liquid's kind, by its file's path, as <c>liquids/lava.json</c>.</param>
[ModRecord("liquid_crossing")]
public sealed record LiquidFacts(string Kind);
