using System.Diagnostics.CodeAnalysis;
using Engine.Configuration;
using Engine.Core;
using Engine.Settings;

namespace Engine.Ui;

/// <summary>
/// Makes the rows of a menu of settings (<see cref="OptionsRow"/>): a row that is on or off, a level, a row that opens a
/// page, over any group of the configuration; and the rows of the settings every game has
/// (<see cref="Engine.Settings"/>), ready-made. A game lists the rows its pages show, these among its own. Every word is
/// the game's, asked of its text by name: a row's name is the name of its words, the words saying what it does are named
/// for it with <c>about_</c> after <c>menu_</c>, and the standard rows' names are the constants here.
/// </summary>
/// <param name="session">The game, whose configuration the rows read and write and whose text names them.</param>
public sealed class OptionRows(GameSession session)
{
    /// <summary>The words of a row that is on, and of one that is off.</summary>
    public const string On = "menu_on", Off = "menu_off";

    /// <summary>The names of the sound's rows: the music's volume, the sound effects', and STEREO.</summary>
    public const string MusicName = "menu_bgm", SoundName = "menu_sfx", StereoName = "menu_stereo";

    /// <summary>The names of the lighting's rows, and of the words saying why its sub-items are held while the lights are off.</summary>
    public const string LightsName = "menu_enable_lights", DarknessName = "menu_darkness", Effects3DName = "menu_3d_effects",
        SoftFlashesName = "menu_soft_flashes", HeldByLights = "menu_held_lights";

    /// <summary>The names of the rows of how much moves and flashes.</summary>
    public const string ReducedMotionName = "menu_reduced_motion", FlashingName = "menu_flashing";

    /// <summary>The names of the rows of the window and of what the game is drawn with; a renderer's own words are named for it after <c>menu_renderer_</c>.</summary>
    public const string FullScreenName = "menu_full_screen", RendererName = "menu_renderer", RendererInUseName = "menu_in_use";

    /// <summary>The names of the controller's rows.</summary>
    public const string HapticsName = "menu_haptics", DeadzoneName = "menu_deadzone", DiagonalName = "menu_diagonal",
        BackgroundInputName = "menu_background_input";

    private IConfiguration Settings => session.Configuration;

    /// <summary>The game's words named <paramref name="name"/>, in the player's language.</summary>
    /// <param name="name">The name of the words.</param>
    public string Words(string name) => session.Text.Get(name);

    /// <summary>The game's words named <paramref name="name"/>, where it has them.</summary>
    /// <param name="name">The name of the words.</param>
    public string? WordsIfHad(string name) => session.Text.Has(name) ? Words(name) : null;

    /// <summary>
    /// What the game's text says the row or page named <paramref name="name"/> does, where it says: the words named for it
    /// with <c>about_</c> after <c>menu_</c>.
    /// </summary>
    /// <param name="name">The name of the row's words.</param>
    public string? About(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith("menu_", StringComparison.Ordinal) ? WordsIfHad($"menu_about_{name["menu_".Length..]}") : null;
    }

    /// <summary>ON or OFF, in the player's language.</summary>
    /// <param name="on">Which.</param>
    public string OnOff(bool on) => Words(on ? On : Off);

    /// <summary>The words of a choice of a setting: those named <c>menu_</c>, the setting, and the choice in small letters.</summary>
    /// <param name="setting">The setting's own name in the words' names.</param>
    /// <param name="choice">The choice, as the setting holds it.</param>
    public string ChoiceWords(string setting, string choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return Words($"menu_{setting}_{choice.ToLowerInvariant()}");
    }

    /// <summary>A row that is on or off: a step either way switches it.</summary>
    /// <param name="name">The name of its words.</param>
    /// <param name="isOn">Asked whether it is on.</param>
    /// <param name="set">Switches it.</param>
    public OptionsRow Toggle(string name, Func<bool> isOn, Action<bool> set)
    {
        ArgumentNullException.ThrowIfNull(isOn);
        ArgumentNullException.ThrowIfNull(set);
        return new(Words(name), () => OnOff(isOn()), _ => set(!isOn()), IsOn: isOn, About: About(name));
    }

    /// <summary>A row that is on or off, kept as a setting of the group <typeparamref name="TGroup"/>.</summary>
    /// <typeparam name="TGroup">The group of the configuration the setting is one of.</typeparam>
    /// <param name="name">The name of its words.</param>
    /// <param name="read">Reads the setting from its group.</param>
    /// <param name="written">Answers the group with the setting as given.</param>
    public OptionsRow Flag<[DynamicallyAccessedMembers(ConfigurationBinder.Bindable)] TGroup>(string name, Func<TGroup, bool> read, Func<TGroup, bool, TGroup> written)
        where TGroup : class, new() =>
        Toggle(name, () => read(Settings.Get<TGroup>()), on => Settings.Update<TGroup>(group => written(group, on)));

    /// <summary>A row that is a level, kept as a setting of the group <typeparamref name="TGroup"/>, which keeps it within its own ends.</summary>
    /// <typeparam name="TGroup">The group of the configuration the setting is one of.</typeparam>
    /// <param name="name">The name of its words.</param>
    /// <param name="read">Reads the level from its group.</param>
    /// <param name="written">Answers the group with the level as given.</param>
    /// <param name="step">How far a step takes it.</param>
    /// <param name="most">Its most, by which a look shows how full it is.</param>
    public OptionsRow Level<[DynamicallyAccessedMembers(ConfigurationBinder.Bindable)] TGroup>(string name, Func<TGroup, int> read, Func<TGroup, int, TGroup> written, int step, int most)
        where TGroup : class, new() =>
        new(Words(name), () => $"{read(Settings.Get<TGroup>())}",
            by => Settings.Update<TGroup>(group => written(group, read(group) + by * step)),
            Level: () => read(Settings.Get<TGroup>()) / (float)most, About: About(name));

    /// <summary>A row that opens the page named <paramref name="page"/>.</summary>
    /// <param name="page">The page's name, which is the name of its heading's words.</param>
    /// <param name="name">The name of the row's words; the page's where none is given.</param>
    /// <param name="sub">Whether it is a sub-item of the row above it.</param>
    public OptionsRow Opener(string page, string? name = null, bool sub = false) => new(Words(name ?? page), static () => "", Opens: page, Sub: sub, About: About(page));

    /// <summary><paramref name="rows"/> in the group headed by the words named <paramref name="heading"/>, where the game's text has them; as they are where it has not.</summary>
    /// <param name="heading">The name of the group's heading's words.</param>
    /// <param name="rows">The rows of the group.</param>
    public OptionsRow[] InGroup(string heading, OptionsRow[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return session.Text.Has(heading) ? [.. rows.Select(row => row with { Group = Words(heading) })] : rows;
    }

    /// <summary>The sound's rows: the music's volume, the sound effects', and STEREO.</summary>
    public OptionsRow[] Audio() =>
    [
        Level<AudioSettings>(MusicName, group => group.MusicVolume, (group, level) => group with { MusicVolume = level }, AudioSettings.LevelStep, AudioSettings.FullLevel),
        Level<AudioSettings>(SoundName, group => group.SoundVolume, (group, level) => group with { SoundVolume = level }, AudioSettings.LevelStep, AudioSettings.FullLevel),
        Flag<AudioSettings>(StereoName, group => group.Stereo, (group, on) => group with { Stereo = on }),
    ];

    /// <summary>Whether the lights are off, which holds the lighting's sub-items.</summary>
    public bool LightsOff() => !Settings.Get<DisplaySettings>().Lights;

    /// <summary>ENABLE LIGHTS: every lighting effect, on or off.</summary>
    public OptionsRow Lights() => Flag<DisplaySettings>(LightsName, group => group.Lights, (group, on) => group with { Lights = on });

    /// <summary>The darkness, a sub-item of the lighting: held at none while the lights are off.</summary>
    public OptionsRow Darkness() =>
        new(Words(DarknessName), () => LightsOff() ? "0" : $"{Settings.Get<DisplaySettings>().Darkness}",
            by => Settings.Update<DisplaySettings>(group => group with { Darkness = group.Darkness + by * DisplaySettings.DarknessStep }), LightsOff,
            Sub: true, Level: () => LightsOff() ? 0 : Settings.Get<DisplaySettings>().Darkness / (float)DisplaySettings.FullLevel, HeldWhy: WordsIfHad(HeldByLights),
            About: About(DarknessName));

    /// <summary>The effects in depth, a sub-item of the lighting, which lights them: held off while the lights are off.</summary>
    public OptionsRow Effects3D() =>
        Toggle(Effects3DName, () => !LightsOff() && Settings.Get<DisplaySettings>().Effects3D, on => Settings.Update<DisplaySettings>(group => group with { Effects3D = on })) with
        {
            Locked = LightsOff, Sub = true, HeldWhy = WordsIfHad(HeldByLights),
        };

    /// <summary>SOFT FLASHES, a sub-item of the lighting that is never held.</summary>
    public OptionsRow SoftFlashes() => Flag<DisplaySettings>(SoftFlashesName, group => group.SoftFlashes, (group, on) => group with { SoftFlashes = on }) with { Sub = true };

    /// <summary>REDUCED MOTION.</summary>
    public OptionsRow ReducedMotion() => Flag<DisplaySettings>(ReducedMotionName, group => group.ReducedMotion, (group, on) => group with { ReducedMotion = on });

    /// <summary>FLASHING.</summary>
    public OptionsRow Flashing() => Flag<DisplaySettings>(FlashingName, group => group.Flashing, (group, on) => group with { Flashing = on });

    /// <summary>FULL SCREEN.</summary>
    public OptionsRow FullScreen() => Flag<DisplaySettings>(FullScreenName, group => group.FullScreen, (group, on) => group with { FullScreen = on });

    /// <summary>
    /// RENDERER, what the game is drawn with from its next start, stepped through AUTO and the renderers this machine's
    /// game offers; and under it IN USE, what it is drawn with now.
    /// </summary>
    /// <param name="stepped">Called once it is stepped, as a menu whose rows go by it lays its page out again; null for nothing.</param>
    public OptionsRow[] Renderer(Action? stepped = null) =>
    [
        new(Words(RendererName), () => ChoiceWords("renderer", Settings.Get<DisplaySettings>().Renderer),
            by =>
            {
                Settings.Update<DisplaySettings>(group => group.WithRendererStepped(by));
                stepped?.Invoke();
            }, About: About(RendererName)),
        new(Words(RendererInUseName), () => ChoiceWords("renderer", DisplaySettings.NameOf(Core.Renderer.Running)
            ?? throw new InvalidOperationException($"The game is drawn with {Core.Renderer.Running}, which RENDERER names none of.")), Sub: true,
            About: About(RendererInUseName)),
    ];

    /// <summary>HAPTICS: whether rumbles are felt.</summary>
    public OptionsRow Haptics() => Flag<ControlSettings>(HapticsName, group => group.Haptics, (group, on) => group with { Haptics = on });

    /// <summary>The controller's rows: the sticks' deadzone and how wide their diagonals are, and BACKGROUND INPUT.</summary>
    public OptionsRow[] Gamepad() =>
    [
        Level<ControlSettings>(DeadzoneName, group => group.Deadzone, (group, level) => group with { Deadzone = level }, ControlSettings.LevelStep / 2, ControlSettings.FullLevel),
        Level<ControlSettings>(DiagonalName, group => group.Diagonal, (group, level) => group with { Diagonal = level }, ControlSettings.LevelStep / 2, ControlSettings.WidestDiagonal),
        Flag<ControlSettings>(BackgroundInputName, group => group.BackgroundInput, (group, on) => group with { BackgroundInput = on }),
    ];
}
