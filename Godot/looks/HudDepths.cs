using Engine.Mods;

namespace Engine.Looks;

/// <summary>Where a pen of a look of the HUD draws (#5311), by name.</summary>
[ModNames("HUD depths")]
public static class HudDepths
{
    /// <summary>
    /// Under the HUD, over the room and all that is shown with it. A pen here may read the room beneath it (<c>reads_beneath</c>), one
    /// for a look: all the look draws here is then drawn in the game's picture, the room's, so that the pause screen, the screen's fades and the player's
    /// filter are laid over it, where otherwise it is drawn with the HUD, over them.
    /// </summary>
    public const string UnderHud = "under_hud";

    /// <summary>
    /// Under the HUD, over all the game shows beneath it, its covers too, as the one that darkens all but the player as they die: drawn with the HUD, in its own
    /// picture, whatever a pen at <see cref="UnderHud"/> reads.
    /// </summary>
    public const string OverCovers = "over_covers";

    /// <summary>With the HUD, just in front of what the game draws of it: in the HUD's picture, where a pen of the look reads that (<c>reads_hud</c>).</summary>
    public const string OnHud = "on_hud";

    /// <summary>In front of the HUD.</summary>
    public const string OverHud = "over_hud";

    /// <summary>That <paramref name="name"/> is such a depth. Within one, the pens are drawn in the order the look's data gives them.</summary>
    /// <param name="name">The name, as a look's data gives it.</param>
    /// <returns>Always 0: the layer the pen is laid in says which is over which.</returns>
    /// <exception cref="ArgumentException">There is no such depth.</exception>
    public static int Of(string name) => name is UnderHud or OverCovers or OnHud or OverHud ? 0
        : throw new ArgumentException($"\"{name}\" is no depth a look of the HUD draws at: one of {UnderHud}, {OverCovers}, {OnHud} or {OverHud} is.");
}
