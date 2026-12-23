using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What a light a look makes has beyond its place, reach, strength and colour (#5311), as the game's own lights have these
/// things: each left out it has not.
/// </summary>
/// <param name="Down">How far it reaches down, in pixels: given, it is a flat oval, as bright all over as at its middle nearly to its edge, its reach across and this down; left out, it is round, brightest at its middle and fading to its edge.</param>
/// <param name="Shadows">Whether the room's blocks, and what stops light as a closed door does, cast shadows in it.</param>
/// <param name="Air">Whether it shows in the room's air, as a lamp's beam does, its shadows falling there too.</param>
[ModRecord("light_options")]
public sealed record LightOptions(double? Down, bool? Shadows, bool? Air);
