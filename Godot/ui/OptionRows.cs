using Engine.Configuration;
using Engine.Core;
using Engine.Settings;

namespace Engine.Ui;

/// <summary>
/// Makes the rows of a menu of settings (<see cref="OptionsRow"/>): the row of any setting a
/// <see cref="ConfigurationAttribute"/> made, by what it is; a row that is on or off, and one that opens a page; and those of
/// the settings every game has (<see cref="StandardSettings"/>) that do more than their kind. A game lists the rows its pages show, these among its own. Every word is
/// the game's, asked of its text by name: a row's name is the name of its words, the words saying what it does are named
/// for it with <c>about_</c> after <c>menu_</c>.
/// </summary>
/// <param name="session">The game, whose configuration the rows read and write and whose text names them.</param>
public sealed partial class OptionRows(GameSession session)
{
    /// <summary>The words of a row that is on, and of one that is off.</summary>
    public const string On = "menu_on", Off = "menu_off";

    /// <summary>The name of the words saying why the lighting's sub-items are held while the lights are off.</summary>
    public const string HeldByLights = "menu_held_lights";

    /// <summary>What the rows read and write the settings of.</summary>
    private IConfiguration Configuration => session.Configuration;

    /// <summary>ENABLE LIGHTS, which holds the lighting's sub-items while it is off.</summary>
    [Configuration("Lighting:EnableLights")]
    private partial bool Lights { get; }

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

    /// <summary>Whether the lights are off, which holds the lighting's sub-items.</summary>
    public bool LightsOff() => !Lights;

    /// <summary>The darkness, a sub-item of the lighting: held at none while the lights are off.</summary>
    public OptionsRow Darkness()
    {
        OptionsRow row = Of("Lighting:Darkness");
        return row with
        {
            Shows = () => LightsOff() ? "0" : row.Shows(), Level = () => LightsOff() ? 0 : row.Level!(), Locked = LightsOff, Sub = true, HeldWhy = WordsIfHad(HeldByLights),
        };
    }

    /// <summary>The effects in depth, a sub-item of the lighting, which lights them: held off while the lights are off.</summary>
    public OptionsRow Effects3D()
    {
        OptionsRow row = Of("Lighting:3dEffects");
        bool IsOn() => !LightsOff() && row.IsOn!();
        return row with { Shows = () => OnOff(IsOn()), IsOn = IsOn, Locked = LightsOff, Sub = true, HeldWhy = WordsIfHad(HeldByLights) };
    }

    /// <summary>The row of the setting a <see cref="ConfigurationAttribute"/> made at <paramref name="path"/>.</summary>
    /// <param name="path">The setting's page and its name, parted by ':'.</param>
    public OptionsRow Of(string path) => Of(ConfiguredSettings.At(path));

    /// <summary>
    /// The row of <paramref name="setting"/>, by what it is: on or off, a level or a choice. Its words are named for it,
    /// <c>menu_</c> and its name in small letters (<c>menu_fast_elevators</c>), and a choice's as <see cref="ChoiceWords"/> names them.
    /// </summary>
    /// <param name="setting">A setting a <see cref="ConfigurationAttribute"/> made.</param>
    public OptionsRow Of(ConfiguredSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        string own = World.PlacedKind.SnakeCase(setting.Name), name = $"menu_{own}";
        return setting switch
        {
            SwitchSetting on => Toggle(name, () => on.Read(Configuration), now => on.Write(Configuration, now)),
            LevelSetting level => new(Words(name), () => $"{level.Read(Configuration)}", by => level.Write(Configuration, level.Read(Configuration) + by * level.Step),
                Level: () => (level.Read(Configuration) - level.Min) / (float)(level.Max - level.Min), About: About(name)),
            ChoiceSetting choice => new(Words(name), () => ChoiceWords(own, choice.Read(Configuration)),
                by => choice.Write(Configuration, Choices.Stepped(choice.Read(Configuration), choice.Choices, by)), About: About(name)),
            _ => throw new ArgumentException($"There is no row for a {setting.GetType().Name}.", nameof(setting)),
        };
    }

    /// <summary>
    /// A page of every setting the game's <see cref="ConfigurationAttribute"/>s put on <paramref name="pages"/>, in the
    /// order of the pages given and of the settings' names in each, headed by the words named <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The page's name, which is the name of its heading's words.</param>
    /// <param name="pages">The pages it shows the settings of, as the settings' paths name them.</param>
    /// <param name="within">The page it is opened from, by its name; null for a first page.</param>
    public OptionsPage SettingsPage(string name, IEnumerable<string> pages, string? within = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return new(name, Words(name), [.. pages.SelectMany(page => ConfiguredSettings.All.Where(setting => setting.Page == page)).Select(Of)], within);
    }

    /// <summary>
    /// RENDERER, what the game is drawn with from its next start, stepped through AUTO and the renderers this machine's
    /// game offers; and under it IN USE, what it is drawn with now.
    /// </summary>
    /// <param name="stepped">Called once it is stepped, as a menu whose rows go by it lays its page out again; null for nothing.</param>
    public OptionsRow[] Renderer(Action? stepped = null) =>
    [
        Of("Display:Renderer") with
        {
            Changes = by =>
            {
                new StandardSettings(Configuration).StepRenderer(by);
                stepped?.Invoke();
            },
        },
        new(Words("menu_in_use"), () => ChoiceWords("renderer", StandardSettings.NameOf(Core.Renderer.Running)
            ?? throw new InvalidOperationException($"The game is drawn with {Core.Renderer.Running}, which RENDERER names none of.")), Sub: true,
            About: About("menu_in_use")),
    ];
}
