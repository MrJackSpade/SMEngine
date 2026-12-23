using System.Runtime.InteropServices;
using Godot;

namespace Engine.Core;

/// <summary>
/// A way Godot can draw the game: a rendering method and the graphics driver it runs on. Godot picks
/// them as it starts, before any of the game runs, from its project settings; a renderer the game chooses is written
/// where Godot reads them then (<see cref="StartWith"/>), and the game is drawn with it from its next start.
/// </summary>
/// <param name="Method">Godot's name for the rendering method, such as "gl_compatibility" or "forward_plus".</param>
/// <param name="Driver">Godot's name for the graphics driver, such as "opengl3" or "vulkan".</param>
public sealed record Renderer(string Method, string Driver)
{
    /// <summary>The project's own: Godot's Compatibility renderer on the system's OpenGL driver.</summary>
    public static readonly Renderer OpenGl = new("gl_compatibility", "opengl3");

    /// <summary>The Compatibility renderer through ANGLE, which draws OpenGL with Direct3D 11.</summary>
    public static readonly Renderer Direct3D11 = new("gl_compatibility", "opengl3_angle");

    /// <summary>Godot's Forward+ renderer on Vulkan.</summary>
    public static readonly Renderer Vulkan = new("forward_plus", "vulkan");

    /// <summary>Godot's Mobile renderer on Vulkan, made for a handheld's graphics card.</summary>
    public static readonly Renderer VulkanMobile = new("mobile", "vulkan");

    /// <summary>Godot's Forward+ renderer on Direct3D 12.</summary>
    public static readonly Renderer Direct3D12 = new("forward_plus", "d3d12");

    /// <summary>
    /// The file Godot reads its renderer from as it starts, before the game runs: the settings it lays over the exported
    /// game's own from beside the program, which move with the game (#4791). It is Godot's, and may hold settings of
    /// another's making, which are left as they are; the player's choice is kept with the options. An Android app writes
    /// nothing beside its program, nor does a macOS one: there it is the file in Godot's user folder that the project has
    /// Godot read besides (<c>application/config/project_settings_override.android</c>, #4898, and <c>.macos</c>, #5359).
    /// </summary>
    private static string StartupFile => IsAndroid || IsMac
        ? ProjectSettings.GlobalizePath(ProjectSettings.GetSettingWithOverride("application/config/project_settings_override").AsString())
        : Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? throw new InvalidOperationException("The game's executable has no folder."), "override.cfg");

    /// <summary>The section of Godot's settings the file holds: the rendering settings.</summary>
    private const string Section = "rendering";

    /// <summary>The platform's name in the names of Godot's settings that differ by platform.</summary>
    private static string Platform => OS.HasFeature("windows") ? "windows" : IsAndroid ? "android" : IsMac ? "macos" : "linuxbsd";

    /// <summary>Whether this is the Android game.</summary>
    private static bool IsAndroid => OS.HasFeature("android");

    /// <summary>Whether this is the game on macOS.</summary>
    private static bool IsMac => OS.HasFeature("macos");

    /// <summary>Whether the renderer is chosen in the game: on a computer or an Android device, where the game is drawn.</summary>
    public static bool AreChosen => (OS.HasFeature("pc") || IsAndroid) && DisplayServer.GetName() != "headless";

    /// <summary>
    /// Whether anything is drawn: not where Godot runs headless, as the checks and the movies' replays do, on its dummy
    /// renderer, where a viewport is never drawn and has no picture to read back.
    /// </summary>
    public static bool Draws => DisplayServer.GetName() != "headless";

    /// <summary>Whether Godot reads the renderer chosen as it starts: in an exported game.</summary>
    public static bool StartsAsChosen => OS.HasFeature("template");

    /// <summary>
    /// The renderers this machine's game can start with: on Windows, OpenGL, Direct3D 11, Vulkan and Direct3D 12; on
    /// Linux and macOS, OpenGL and Vulkan; on Android, every one Godot has there: OpenGL, and Vulkan by its Mobile renderer and by
    /// Forward+. A device with no Vulkan to start with is drawn with OpenGL, by Godot's own choice (<see cref="Running"/>).
    /// </summary>
    public static IReadOnlyList<Renderer> Offered { get; } = OS.HasFeature("windows") ? [OpenGl, Direct3D11, Vulkan, Direct3D12]
        : IsAndroid ? [OpenGl, VulkanMobile, Vulkan] : [OpenGl, Vulkan];

    /// <summary>
    /// The renderer the game's own start had Godot start with as this run began, none for Godot's own choice
    /// (<see cref="GameLoop"/>): a renderer chosen since is drawn with from the next start.
    /// </summary>
    public static Renderer? StartedWith { get; private set; }

    /// <summary>Notes the renderer the game's own start had Godot start with as this run began.</summary>
    /// <param name="renderer">The renderer; null for Godot's own choice.</param>
    public static void NoteStarted(Renderer? renderer) => StartedWith = renderer;

    /// <summary>
    /// Whether <paramref name="chosen"/>, or the computer's own for none, is other than the renderer the game started
    /// with, and so is drawn with from its next start.
    /// </summary>
    /// <param name="chosen">The renderer the player has chosen; null for none.</param>
    public static bool AwaitsStart(Renderer? chosen) => (chosen ?? ForMachine()) != StartedWith;

    /// <summary>Ends the program and starts it again with the arguments it was started with: Godot reads its renderer only as it starts.</summary>
    public static void StartAgain()
    {
        OS.SetRestartOnExit(true, StartArguments());
        ((SceneTree)Godot.Engine.GetMainLoop()).Quit();
    }

    /// <summary>
    /// The arguments the program was started with, Godot's own options among them (a launcher's <c>--log-file</c>,
    /// say), which Godot's list of them (<see cref="OS.GetCmdlineArgs"/>) leaves out: the system's own command line.
    /// </summary>
    /// <exception cref="InvalidOperationException">Windows could not split the command line.</exception>
    private static string[] StartArguments()
    {
        if (IsMac)
        {
            // The first is the program.
            nint all = Marshal.ReadIntPtr(_NSGetArgv());
            return [.. Enumerable.Range(1, Marshal.ReadInt32(_NSGetArgc()) - 1).Select(at => Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(all, at * nint.Size))!)];
        }

        if (!OS.HasFeature("windows"))
        {
            // Each argument is ended by a nought; the first is the program.
            string[] all = File.ReadAllText("/proc/self/cmdline").Split('\0');
            return all[1..^1];
        }

        nint list = CommandLineToArgvW(GetCommandLineW(), out int count);
        if (list == 0)
            throw new InvalidOperationException($"The program's command line could not be split: error {Marshal.GetLastPInvokeError()}.");
        try
        {
            return [.. Enumerable.Range(1, count - 1).Select(at => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, at * nint.Size))!)];
        }
        finally
        {
            LocalFree(list);
        }
    }

    /// <summary>Where macOS keeps the count of the program's arguments.</summary>
    [DllImport("libSystem.dylib")]
    private static extern nint _NSGetArgc();

    /// <summary>Where macOS keeps the place of the program's arguments.</summary>
    [DllImport("libSystem.dylib")]
    private static extern nint _NSGetArgv();

    /// <summary>The command line the program was started with, whole, as Windows holds it: UTF-16 text ended by a nought, not to be freed.</summary>
    [DllImport("kernel32.dll")]
    private static extern nint GetCommandLineW();

    /// <summary>Windows' own splitting of a command line into its arguments, the program the first.</summary>
    /// <param name="commandLine">Where the command line is, as UTF-16 text ended by a nought.</param>
    /// <param name="count">How many arguments there are, the program among them.</param>
    /// <returns>Where the arguments' places are, one after another, to be freed with <see cref="LocalFree"/>; 0 where it failed.</returns>
    [DllImport("shell32.dll", SetLastError = true)]
    private static extern nint CommandLineToArgvW(nint commandLine, out int count);

    /// <summary>Frees memory Windows gave.</summary>
    /// <param name="memory">Where the memory is.</param>
    /// <returns>0 once it is freed, or <paramref name="memory"/> where it could not be.</returns>
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);

    /// <summary>The renderer the game is drawn with now, as Godot started it, its own fallbacks taken.</summary>
    public static Renderer Running => new(RenderingServer.GetCurrentRenderingMethod(), RenderingServer.GetCurrentRenderingDriverName());

    /// <summary>
    /// The renderer this computer draws the game with when none is chosen: Vulkan on Windows with an AMD graphics card,
    /// whose OpenGL driver stalls as it compiles; none elsewhere, Godot choosing as its project settings say.
    /// </summary>
    public static Renderer? ForMachine()
    {
        string vendor = RenderingServer.GetVideoAdapterVendor();
        bool amd = vendor.StartsWith("ATI Technologies", StringComparison.Ordinal) || vendor.StartsWith("AMD", StringComparison.Ordinal)
            || vendor.StartsWith("Advanced Micro Devices", StringComparison.Ordinal);
        return OS.HasFeature("windows") && amd ? Vulkan : null;
    }

    /// <summary>
    /// Has Godot start with <paramref name="renderer"/>, or with its own choice for none: writes into the file it reads its
    /// renderer from as it starts, or takes out of it, the settings that say so. A renderer chosen is the one Godot starts
    /// with: its own swap of OpenGL for Direct3D 11 on the graphics cards it lists is turned off. Answers whether that
    /// changed the file. Nothing is written where Godot does not read it (<see cref="StartsAsChosen"/>).
    /// </summary>
    /// <param name="renderer">The renderer; null for Godot's own choice.</param>
    /// <exception cref="IOException">The file could not be read, written or removed.</exception>
    public static bool StartWith(Renderer? renderer)
    {
        if (!StartsAsChosen)
            return false;
        var settings = new ConfigFile();
        if (File.Exists(StartupFile) && settings.Parse(File.ReadAllText(StartupFile)) is not Error.Ok and var failed)
            throw new IOException($"The renderer's file {StartupFile} could not be read: {failed}.");
        if (!SetIn(settings, renderer))
            return false;
        if (settings.GetSections().Length > 0)
            File.WriteAllText(StartupFile, settings.EncodeToText());
        else
            File.Delete(StartupFile);
        return true;
    }

    /// <summary>
    /// Puts into <paramref name="settings"/> those of Godot's that start it with <paramref name="renderer"/>, and takes out
    /// the ones another renderer had there, or all of them for none; every other setting is left. Answers whether any changed.
    /// </summary>
    /// <param name="settings">What the file Godot reads as it starts holds.</param>
    /// <param name="renderer">The renderer; null for Godot's own choice.</param>
    internal static bool SetIn(ConfigFile settings, Renderer? renderer)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Dictionary<string, Variant> wanted = renderer?.Settings() ?? [];
        bool changed = false;
        foreach (string name in (string[])[MethodSetting, CompatibilityDriver, AngleSwap, DeviceDriver])
        {
            bool has = settings.HasSectionKey(Section, name);
            if (!wanted.TryGetValue(name, out Variant value))
            {
                if (has)
                    settings.EraseSectionKey(Section, name);
                changed |= has;
                continue;
            }

            if (has && GD.VarToStr(settings.GetValue(Section, name)) == GD.VarToStr(value))
                continue;
            settings.SetValue(Section, name, value);
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Godot's settings a renderer is chosen by: the method, the driver of each of its two kinds on this platform, and the
    /// graphics cards it swaps OpenGL for Direct3D 11 on. A handheld's method is a setting of its own, read in place of
    /// the other there.
    /// </summary>
    private const string AngleSwap = "gl_compatibility/force_angle_on_devices";

    /// <summary>The setting that holds the rendering method on this platform.</summary>
    private static string MethodSetting => IsAndroid ? "renderer/rendering_method.mobile" : "renderer/rendering_method";

    /// <summary>The setting that holds the Compatibility renderer's driver on this platform.</summary>
    private static string CompatibilityDriver => $"gl_compatibility/driver.{Platform}";

    /// <summary>The setting that holds the driver of Forward+ and Mobile on this platform.</summary>
    private static string DeviceDriver => $"rendering_device/driver.{Platform}";

    /// <summary>Godot's rendering settings that start it with this renderer.</summary>
    private Dictionary<string, Variant> Settings() => Method == OpenGl.Method
        ? new() { [MethodSetting] = Method, [CompatibilityDriver] = Driver, [AngleSwap] = new Godot.Collections.Array() }
        : new() { [MethodSetting] = Method, [DeviceDriver] = Driver };
}
