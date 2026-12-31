using Engine.Configuration;
using Engine.Core;
using Engine.Shared;
using Engine.World;

namespace Engine.Settings;

/// <summary>
/// The settings any game has that the engine goes by itself, as <paramref name="configuration"/> has them: how the game is
/// shown and heard, how the sticks are read, whether rumbles are felt. The engine applies them (<see cref="Apply"/>) and a
/// game's definition answers from them unless a game says otherwise. A setting one class alone goes by is that class's own
/// property (<see cref="ConfigurationAttribute"/>).
/// </summary>
/// <param name="configuration">The player's configuration, read each time a setting is asked for.</param>
public readonly partial struct StandardSettings(IConfiguration configuration)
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

    /// <summary>The widest a stick's diagonal is set to, in degrees.</summary>
    public const int WidestDiagonal = 90;

    /// <summary>The computer's own renderer, as RENDERER names it.</summary>
    public const string AutoRenderer = "AUTO";

    /// <summary>The name RENDERER gives each renderer a game may offer.</summary>
    private const string OpenGl = "OPENGL", Direct3D11 = "D3D11", Vulkan = "VULKAN", Direct3D12 = "D3D12", VulkanMobile = "VULKAN_MOBILE";

    /// <summary>Each renderer a game may offer, by the name RENDERER gives it.</summary>
    private static readonly Dictionary<string, Renderer> RendererNames = new()
    {
        [OpenGl] = Core.Renderer.OpenGl, [Direct3D11] = Core.Renderer.Direct3D11, [Vulkan] = Core.Renderer.Vulkan, [Direct3D12] = Core.Renderer.Direct3D12,
        [VulkanMobile] = Core.Renderer.VulkanMobile,
    };

    /// <summary>What the settings are read from and written to.</summary>
    private IConfiguration Configuration => configuration;

    /// <summary>Every lighting effect: the rooms' darkness, the light things give off and throw, and their shadows.</summary>
    [Configuration("Lighting:EnableLights", Key = "DisplaySettings:Lights", Default = true, Order = 10)]
    public partial bool Lights { get; }

    /// <summary>
    /// How dark the rooms are while the lights are on: from none, through the lighting's usual darkness
    /// at <see cref="UsualDarkness"/>, to twice it at the most.
    /// </summary>
    [Configuration("Lighting:Darkness", Key = "DisplaySettings:Darkness", Default = DefaultDarkness, Max = FullLevel, Step = DarknessStep, Order = 20, Sub = true, Row = typeof(Ui.DarknessRows))]
    public partial int Darkness { get; }

    /// <summary>Every effect drawn in depth in place of flat pictures: shots, blasts, liquids and particles.</summary>
    [Configuration("Lighting:3dEffects", Key = "DisplaySettings:Effects3D", Default = true, Order = 40, Sub = true, Row = typeof(Ui.Effects3DRows))]
    public partial bool Effects3D { get; }

    /// <summary>
    /// SOFT FLASHES: every light that flashes, flickers or pulses, and every colour a room's effect changes, moves by a fifth
    /// of its peak an update at most (<see cref="World.SoftFlashes"/>), so nothing flashes from dark to full at once.
    /// Only what is seen changes. Off by default.
    /// </summary>
    [Configuration("Lighting:SoftFlashes", Key = "DisplaySettings:SoftFlashes", Order = 50, Sub = true)]
    [Configuration("Graphics:SoftFlashes", Layout = "Modern", Order = 70)]
    public partial bool SoftFlashes { get; }

    /// <summary>
    /// FULL SCREEN (#4446): the game fills the screen on a computer, in place of a window, as the game's window asks
    /// (<see cref="GameDefinition.DisplayWindow"/>). Off by default; the machine's.
    /// </summary>
    [Configuration("Display:FullScreen", Key = "DisplaySettings:FullScreen", Order = 30)]
    public partial bool FullScreen { get; set; }

    /// <summary>
    /// RENDERER: what the game is drawn with, from its next start: AUTO by default, the machine's own
    /// (<see cref="Core.Renderer.ForMachine"/>), or one of the renderers its game offers (<see cref="Core.Renderer.Offered"/>).
    /// The machine's.
    /// </summary>
    [Configuration("Display:Renderer", Key = "DisplaySettings:Renderer", Default = AutoRenderer, Choices = [AutoRenderer, OpenGl, Direct3D11, Vulkan, Direct3D12, VulkanMobile], Order = 40)]
    public partial string Renderer { get; set; }

    /// <summary>How loud the music plays, from none to full (#3033).</summary>
    [Configuration("Audio:Bgm", Key = "AudioSettings:MusicVolume", Default = FullLevel, Max = FullLevel, Step = LevelStep, Order = 10)]
    public partial int MusicVolume { get; }

    /// <summary>How loud the sound effects play, from none to full (#3033).</summary>
    [Configuration("Audio:Sfx", Key = "AudioSettings:SoundVolume", Default = FullLevel, Max = FullLevel, Step = LevelStep, Order = 20)]
    public partial int SoundVolume { get; }

    /// <summary>
    /// STEREO: a sound made by something in the room (an enemy, a door, a block breaking) is heard from its side of the
    /// display. Off, every sound is heard as its own data has it. On by default.
    /// </summary>
    [Configuration("Audio:Stereo", Key = "AudioSettings:Stereo", Default = true, Order = 30)]
    public partial bool Stereo { get; }

    /// <summary>
    /// DEADZONE (#4747): how far, of its whole reach, a controller's stick or trigger is pushed before what it is bound to
    /// is held, in hundredths. Godot's own for an action by default, 0.2 (<see cref="Input.StickReading.Standard"/>).
    /// </summary>
    [Configuration("Gamepad:Deadzone", Key = "ControlSettings:Deadzone", Default = 20, Max = FullLevel, Step = LevelStep / 2, Order = 20)]
    public partial int Deadzone { get; }

    /// <summary>
    /// DIAGONAL (#4747): how wide each of a stick's diagonals is, in degrees, from none to 90; by default as wide as each
    /// direction, an eighth of the round (<see cref="Input.StickReading.Standard"/>).
    /// </summary>
    [Configuration("Gamepad:Diagonal", Key = "ControlSettings:Diagonal", Default = 45, Max = WidestDiagonal, Step = LevelStep / 2, Order = 30)]
    public partial int Diagonal { get; }

    /// <summary>HAPTICS: the big explosions are felt, a rumble of the controller played on, or of a phone or handheld itself. On by default.</summary>
    [Configuration("Gamepad:Haptics", Key = "ControlSettings:Haptics", Default = true, Order = 10)]
    public partial bool Haptics { get; }

    /// <summary>BACKGROUND INPUT (#4720): the controller is read while the game's window is not in focus. Off by default.</summary>
    [Configuration("Gamepad:BackgroundInput", Key = "ControlSettings:BackgroundInput", Order = 40)]
    public partial bool BackgroundInput { get; }

    /// <summary>Whether the effects are drawn in depth: 3D EFFECTS on, and the lights on too, which light them (#4517).</summary>
    public bool InDepth => Lights && Effects3D;

    /// <summary>The darkness as a share of the usual (<see cref="UsualDarkness"/>), up to two: none while the lights are off.</summary>
    public float DarknessShare => Lights ? Darkness / (float)UsualDarkness : 0;

    /// <summary>The music's volume as a share of full.</summary>
    public float MusicShare => MusicVolume / (float)FullLevel;

    /// <summary>The sound effects' volume as a share of full.</summary>
    public float SoundShare => SoundVolume / (float)FullLevel;

    /// <summary>How the sticks are read, as <see cref="Deadzone"/> and <see cref="Diagonal"/> have it.</summary>
    public Input.StickReading StickReading => new(Deadzone / (float)FullLevel, Diagonal);

    /// <summary>The renderer chosen, or none for the computer's own.</summary>
    public Renderer? ChosenRenderer => RendererNamed(Renderer);

    /// <summary>The name RENDERER gives <paramref name="renderer"/>, or none for one it does not name.</summary>
    /// <param name="renderer">The renderer, known by its method and its driver.</param>
    public static string? NameOf(Renderer renderer) => RendererNames.FirstOrDefault(named => named.Value == renderer).Key;

    /// <summary>The renderer RENDERER's choice <paramref name="name"/> names; null for AUTO, the machine's own.</summary>
    /// <param name="name">One of RENDERER's choices.</param>
    public static Renderer? RendererNamed(string name) => name != AutoRenderer ? RendererNames[name] : null;

    /// <summary>Chooses the renderer <paramref name="by"/> steps on from the one chosen, among AUTO and those this computer's game offers, round again past either end.</summary>
    /// <param name="by">How many renderers on, less than nothing for back.</param>
    public void StepRenderer(int by) => Renderer = SteppedRenderer(Renderer, by);

    /// <summary>The choice of RENDERER <paramref name="by"/> steps on from <paramref name="chosen"/>, among AUTO and those this computer's game offers, round again past either end.</summary>
    /// <param name="chosen">The choice it steps from.</param>
    /// <param name="by">How many renderers on, less than nothing for back.</param>
    public static string SteppedRenderer(string chosen, int by) =>
        Choices.Stepped(chosen, [AutoRenderer, .. Core.Renderer.Offered.Select(renderer => NameOf(renderer)!)], by);

    /// <summary>
    /// Sets the session as its settings now stand: the lights, the effects in depth, the darkness and the softening of
    /// flashes; whether a controller is heard while the game is not in front; and how the sticks are read. A game calls
    /// it as a setting changes, and may call it every update.
    /// </summary>
    /// <param name="session">The session, whose configuration holds the settings.</param>
    public static void Apply(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var settings = new StandardSettings(session.Configuration);
        session.Light.Switch(Look.Lighting, settings.Lights);
        session.Light.Switch(Look.InDepth, settings.InDepth);
        session.Light.Darkness = settings.DarknessShare;
        session.Light.SoftensFlashes = settings.SoftFlashes;
        Godot.Input.IgnoreJoypadOnUnfocusedApplication = !settings.BackgroundInput;
        session.Options.Stick = settings.StickReading;
    }
}
