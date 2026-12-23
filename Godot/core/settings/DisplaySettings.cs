using Engine.Shared;

namespace Engine.Settings;

/// <summary>
/// How a game is shown, as any game has it: whether it fills the screen, what it is drawn with, its lights and effects,
/// the filter over its picture, and how much moves and flashes. The section of the configuration named for it; each
/// setting's default is its own. A game with settings of the display of its own keeps them in a record made from this
/// one, which is bound from the same section.
/// </summary>
public record DisplaySettings
{
    /// <summary>The most a level (the darkness, a volume) is set to, and how far a step of it goes.</summary>
    public const int FullLevel = 100, LevelStep = 10;

    /// <summary>
    /// The darkness's usual level, the one every light and glow is given in full at and the darkness is a share of, and
    /// how far a step of it goes: half its most, so a bright screen may be given twice the usual darkness (#4565); in
    /// steps of half a level's, so every darkness it could be set to when the usual was its most can still be set.
    /// </summary>
    public const int UsualDarkness = FullLevel / 2, DarknessStep = LevelStep / 2;

    /// <summary>The darkness a player starts with: lighter than the usual.</summary>
    public const int DefaultDarkness = 40;

    /// <summary>The computer's own renderer, as RENDERER names it.</summary>
    public const string AutoRenderer = "AUTO";

    /// <summary>Each renderer a game may offer, by the name RENDERER gives it.</summary>
    private static readonly Dictionary<string, Core.Renderer> RendererNames = new()
    {
        ["OPENGL"] = Core.Renderer.OpenGl, ["D3D11"] = Core.Renderer.Direct3D11, ["VULKAN"] = Core.Renderer.Vulkan, ["D3D12"] = Core.Renderer.Direct3D12,
        ["VULKAN_MOBILE"] = Core.Renderer.VulkanMobile,
    };

    /// <summary>RENDERER's choices: AUTO and every renderer a game may offer, by its name.</summary>
    public static readonly IReadOnlyList<string> Renderers = [AutoRenderer, .. RendererNames.Keys];

    /// <summary>Every lighting effect: the rooms' darkness, the light things give off and throw, and their shadows.</summary>
    public bool Lights { get; init; } = true;

    /// <summary>
    /// How dark the rooms are while the lights are on: from none, through the lighting's usual darkness
    /// at <see cref="UsualDarkness"/>, to twice it at the most.
    /// </summary>
    public int Darkness { get; init => field = Math.Clamp(value, 0, FullLevel); } = DefaultDarkness;

    /// <summary>Every effect drawn in depth in place of flat pictures: shots, blasts, liquids and particles.</summary>
    public bool Effects3D { get; init; } = true;

    /// <summary>
    /// SOFT FLASHES: every light that flashes, flickers or pulses, and every colour a room's effect changes, moves by a fifth
    /// of its peak an update at most (<see cref="World.SoftFlashes"/>), so nothing flashes from dark to full at once.
    /// Only what is seen changes. Off by default.
    /// </summary>
    public bool SoftFlashes { get; init; }

    /// <summary>
    /// FULL SCREEN (#4446): the game fills the screen on a computer, in place of a window, as the game's window asks
    /// (<see cref="Core.GameDefinition.DisplayWindow"/>). Off by default; the machine's.
    /// </summary>
    public bool FullScreen { get; init; }

    /// <summary>
    /// RENDERER: what the game is drawn with, from its next start: AUTO by default, the machine's own
    /// (<see cref="Core.Renderer.ForMachine"/>), or one of the renderers its game offers (<see cref="Core.Renderer.Offered"/>).
    /// The machine's.
    /// </summary>
    public string Renderer { get; init => field = Choices.Of(value, Renderers, nameof(Core.Renderer)); } = AutoRenderer;

    /// <summary>The filter the picture is drawn through (#4288), by the name the game knows it by; none by default.</summary>
    public string? Filter { get; init; }

    /// <summary>
    /// REDUCED MOTION: what shakes, flickers or slides for show alone holds steady or fades in its place; each screen that
    /// has such motion asks this. Off by default.
    /// </summary>
    public bool ReducedMotion { get; init; }

    /// <summary>
    /// FLASHING (#5082): what is drawn on some updates and not on others, as the player after a hit, is drawn so. Off, it is
    /// drawn on them all. Only what is seen changes. On by default.
    /// </summary>
    public bool Flashing { get; init; } = true;

    /// <summary>Whether the effects are drawn in depth: 3D EFFECTS on, and the lights on too, which light them (#4517).</summary>
    public bool InDepth => Lights && Effects3D;

    /// <summary>The darkness as a share of the usual (<see cref="UsualDarkness"/>), up to two: none while the lights are off.</summary>
    public float DarknessShare => Lights ? Darkness / (float)UsualDarkness : 0;

    /// <summary>The renderer chosen, or none for the computer's own.</summary>
    public Core.Renderer? ChosenRenderer => Renderer != AutoRenderer ? RendererNames[Renderer] : null;

    /// <summary>The name RENDERER gives <paramref name="renderer"/>, or none for one it does not name.</summary>
    /// <param name="renderer">The renderer, known by its method and its driver.</param>
    public static string? NameOf(Core.Renderer renderer) => RendererNames.FirstOrDefault(named => named.Value == renderer).Key;

    /// <summary>These settings with the renderer <paramref name="by"/> steps on from the one chosen, among AUTO and those this computer's game offers, round again past either end.</summary>
    /// <param name="by">How many renderers on, less than nothing for back.</param>
    public DisplaySettings WithRendererStepped(int by)
    {
        string[] offered = [AutoRenderer, .. Core.Renderer.Offered.Select(renderer => NameOf(renderer)!)];
        return this with { Renderer = Choices.Stepped(Renderer, offered, by) };
    }
}
