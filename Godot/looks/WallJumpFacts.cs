using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of the player's jump off a wall (<see cref="LookSignals.PlayerWallJumped"/>, #5311), as it was when they jumped.</summary>
/// <param name="Body">The rectangle of the player's body as they jumped.</param>
[ModRecord("wall_jump")]
public sealed record WallJumpFacts(LookRect Body);
