using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of the room hurting the player (<see cref="LookSignals.PlayerBurned"/>, #5311).</summary>
/// <param name="Source">What of the room hurt them: its liquid's name, as <c>lava</c> or <c>acid</c>, or the name of what heats it, as <c>heat</c>.</param>
[ModRecord("burn")]
public sealed record BurnFacts(string Source);
