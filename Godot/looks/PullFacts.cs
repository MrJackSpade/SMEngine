using Engine.Mods;

namespace Engine.Looks;

/// <summary>How the room's terrain pulls down at a pixel, as sand does, as a look sees it (<c>room:pull_at</c>, #5311).</summary>
/// <param name="Speed">How far it pulls what is in it down each update, in pixels.</param>
/// <param name="HoldsUp">Whether what has its feet in it stands there as on ground, as the sand at the bottom of a pit holds it up.</param>
/// <param name="StopsVerticalSpeed">Whether a move into it ends the speed up and down of what made it, as sand that sinks does, what is in it going down by the pull alone.</param>
[ModRecord("pull")]
public sealed record PullFacts(double Speed, bool HoldsUp, bool StopsVerticalSpeed);
