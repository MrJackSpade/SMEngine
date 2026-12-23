using Engine.Mods;

namespace Engine.World.Effects;

/// <summary>
/// The game's rain as a look that takes its place sees it (#5311, <c>load_particle_rain</c>): whether it falls now, by its own
/// conditions, as the game's rain would fall there, and nothing to change.
/// </summary>
/// <param name="always">Whether, in the room's version, it always falls, whatever the weather: the beginning.</param>
/// <param name="room">The room it falls in.</param>
[ModKind("seen_rain", ForLooks = true)]
public sealed partial class SeenRain(bool always, Room room)
{
    /// <summary>
    /// Whether it falls now: always where the room's file says it always falls then (the beginning of the game, say),
    /// and otherwise while the session's weather rains.
    /// </summary>
    [ForMods]
    internal bool Falls => ParticleRain.Falls(always, room);
}
