using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of a drop left in the room (<see cref="LookSignals.DropMade"/>, #5311).</summary>
/// <param name="Drop">The drop, as a look sees it while it lies: the same handle <c>draw_pickup</c> is handed for it.</param>
/// <param name="Enemy">The enemy it came from, as the room handed it to a look while it lived (<c>room:enemies()</c>), the same handle its death was told with, whether it left the drop as it died or its remains left it after; nil for a drop no enemy left, as one a shot leaves.</param>
[ModRecord("drop_made")]
public sealed record DropFacts(SeenPickup Drop, SeenEnemy? Enemy);
