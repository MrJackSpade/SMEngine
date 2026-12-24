using Engine.Mods;
using Engine.World;
using Godot;

namespace Engine.Looks;

/// <summary>A room's liquid as a look sees it (#5311): what it is and where it lies, and nothing to change.</summary>
/// <param name="liquid">The liquid seen, one of the room's.</param>
[ModKind("seen_liquid", ForLooks = true)]
public sealed partial class SeenLiquid(Liquid liquid) : IViewOf
{
    /// <inheritdoc/>
    public GodotObject Seen => liquid;

    /// <summary>Its name in the room, as "Liquid2".</summary>
    [ForMods]
    private string Name => liquid.Name;

    /// <summary>Its kind, by its file's path, as <c>liquids/water.json</c>.</summary>
    [ForMods]
    private string Kind => liquid.TypeFile;

    /// <summary>How far down the room its surface lies, moving with its tide.</summary>
    [ForMods]
    private double Surface => liquid.Surface.ToNumber();

    /// <summary>How far down the room its surface rests, its tide left out: what a rise or fall moves.</summary>
    [ForMods]
    private double Level => liquid.Level.ToNumber();

    /// <summary>Whether it lies below the room, out of sight.</summary>
    [ForMods]
    private bool LiesBelowRoom => liquid.LiesBelowRoom;

    /// <summary>The colours of the first picture of its body, the most used first; none for a liquid with no body.</summary>
    [ForMods]
    private IReadOnlyList<LookColour> Colours => LookColour.Of(liquid.Colours);

    /// <summary>
    /// The colour the first picture of its body is drawn in on average, each pixel counted by how much of it is drawn; none for
    /// a liquid with no body, or whose picture has nothing drawn.
    /// </summary>
    [ForMods]
    private LookColour? AverageColour => liquid.AverageColour is { } average ? LookColour.Of(average) : null;

    /// <summary>What the game works out of it being stirred; null where the game has no look of its own for it.</summary>
    internal ILiquidStirred? Stirred { get; set; }

    /// <summary>How it is thrown up, for the shader part of its splashes (<c>look:liquid_splash</c>); nil where the game has no look of its own for it.</summary>
    [ForMods]
    internal LiquidSplashing? Splashing => Stirred?.Splashing;

    /// <summary>
    /// The last splashes thrown up of it by the player and the enemies: sixteen, each in the place the shader part of the splashes
    /// takes it (<c>look:liquid_splash</c>, the first as <c>splash0</c> and <c>crossing0</c>), the first four plunges and the rest
    /// spray. None where the game has no look of its own for it. None are thrown with the 3D effects off or with REDUCED MOTION,
    /// and the player throws none while the liquid is held back from them, as behind glass.
    /// </summary>
    [ForMods]
    internal IReadOnlyList<LiquidSplash> Splashes => Stirred?.Splashes ?? [];

    /// <summary>When the last of its splashes is over, by the look clock in seconds, for that shader part (<c>rings_until</c>); -1 where none has been thrown.</summary>
    [ForMods]
    internal double SplashesUntil => Stirred?.SplashesUntil ?? -1;

    /// <summary>What its splashes threw up that has yet to land back on it, or has landed within the last four updates.</summary>
    [ForMods]
    internal IReadOnlyList<LiquidDrop> Drops => Stirred?.Drops ?? [];

    /// <summary>
    /// The bodies at it, the player's first and then the enemies' near its surface: where each lies in it now, and lay as the frame
    /// before was drawn. One that was not there then is not among them until the next frame, and the player is not while the
    /// liquid is held back from them, as behind glass.
    /// </summary>
    [ForMods]
    internal IReadOnlyList<LiquidBody> Bodies => Stirred?.Bodies ?? [];

    /// <summary>
    /// The last points of the player's way under it, where it is water: thirty-two, each in the place the shader part of the water
    /// takes it (<c>look:water_body</c>, the first as <c>trail0</c>). None for any other liquid, and
    /// none is laid while the water is held back from the player, as behind glass.
    /// </summary>
    [ForMods]
    internal IReadOnlyList<LiquidWayPoint> Way => Stirred?.Way ?? [];

    /// <summary>When the last of what the player left along that way is over, by the look clock in seconds, for that shader part (<c>trail_until</c>); -1 where no point has been laid.</summary>
    [ForMods]
    internal double WayUntil => Stirred?.WayUntil ?? -1;
}
