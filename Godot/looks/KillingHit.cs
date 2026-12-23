using Engine.Mods;

namespace Engine.Looks;

/// <summary>The hit that emptied an enemy's health, as a look is told it with the enemy's death (<see cref="DeathFacts"/>, #5311).</summary>
/// <param name="WayX">How far across the hit was going an update, right being more; nought with <paramref name="WayY"/> for one going no way, as a blast's.</param>
/// <param name="WayY">How far down it was going an update, down being more.</param>
/// <param name="Kinds">Every kind it carried, by its name, as <c>rocket</c>.</param>
/// <param name="ByX">How far across the room whoever caused it stood as the enemy died; nil where that is nothing with a place, or gone.</param>
/// <param name="ByY">How far down the room whoever caused it stood as the enemy died.</param>
[ModRecord("killing_hit")]
public sealed record KillingHit(double WayX, double WayY, IReadOnlyList<string> Kinds, double? ByX, double? ByY);
