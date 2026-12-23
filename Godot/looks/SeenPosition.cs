using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>
/// Where a thing stood as a look of it was made (#5311), as a look sees it, for a thing no other view is of: an effect, an
/// enemy's remains or a pickup whose look in depth a look takes the place of. Where it stood, and nothing to change.
/// </summary>
/// <param name="thing">The thing the look is of.</param>
/// <param name="at">Where it stood in the room as the look was made; it is not followed after.</param>
[ModKind("seen_position", ForLooks = true)]
public sealed partial class SeenPosition(Godot.GodotObject thing, PixelPosition at) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => thing;

    /// <summary>Where the thing stood in the room as its look was made.</summary>
    [ForMods]
    private PixelPosition Position => at;
}
