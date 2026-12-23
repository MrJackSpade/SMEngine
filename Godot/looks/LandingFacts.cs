using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of the player's landing (<see cref="LookSignals.PlayerLanded"/>, #5311), as it was when they landed.</summary>
/// <param name="Speed">How fast they came down onto their feet, in pixels an update; none where they came down in some other way than falling.</param>
[ModRecord("landing")]
public sealed record LandingFacts(double Speed);
