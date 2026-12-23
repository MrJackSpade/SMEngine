using Engine.Mods;

namespace Engine.World.Effects;

/// <summary>
/// The game's water dripping from a ceiling as a look that takes its place sees it (#5311, <c>load_dripping_water</c>): where its
/// drips hang, as the game drips from them, and nothing to change.
/// </summary>
/// <param name="drips">Where water drips from, in the room's pixels.</param>
[ModKind("seen_drips", ForLooks = true)]
public sealed partial class SeenDrips(IReadOnlyList<DripPlace> drips)
{
    /// <summary>
    /// Where water drips from, in the room's pixels: the ceiling's tile edge each drip hangs from, of the places the
    /// room's drip blocks hung every other one, as the game's own water drips.
    /// </summary>
    [ForMods]
    private IReadOnlyList<DripPlace> Drips => drips;
}

/// <summary>Where water drips from a ceiling, in the room's pixels (<see cref="SeenDrips"/>).</summary>
/// <param name="X">How far across the room it hangs.</param>
/// <param name="Y">How far down the room it hangs.</param>
[ModRecord("drip_place")]
public sealed record DripPlace(double X, double Y);
