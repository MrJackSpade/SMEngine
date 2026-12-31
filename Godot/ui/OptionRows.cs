using Engine.Configuration;
using Engine.Core;
using Engine.Settings;

namespace Engine.Ui;

/// <summary>
/// Makes the pages and the rows of a menu of settings (<see cref="OptionsRow"/>): the page of each category, every setting
/// and placed row on the page its attribute places it on and every category opened from the one its
/// <see cref="ConfigurationCategoryAttribute"/> names, dressed as the category says (<see cref="CategoryPages"/>); the row of
/// any setting a <see cref="ConfigurationAttribute"/> made, by what it is (<see cref="KindRow"/>); and a row that is on or off,
/// and one that opens a page. What a setting's row does beyond its kind, and a row that is no setting, is the class its
/// attribute names (<see cref="ISettingsRows"/>): nothing here names a setting. Every word is the game's, asked of its text by
/// name: a row's name is the name of its words, the words saying what it does are named for it with <c>about_</c> after
/// <c>menu_</c>, and a category's page is named <c>menu_</c> and its name in small letters.
/// </summary>
/// <param name="session">The game, whose configuration the rows read and write and whose text names them.</param>
public sealed class OptionRows(GameSession session)
{
    /// <summary>The words of a row that is on, and of one that is off.</summary>
    public const string On = "menu_on", Off = "menu_off";

    /// <summary>The name of the words saying why the lighting's sub-items are held while the lights are off.</summary>
    public const string HeldByLights = "menu_held_lights";

    /// <summary>The name of the words saying why a row of an option that changes play is held while play is held to the game's own.</summary>
    public const string HeldByPlay = "menu_held_tas_sync";

    /// <summary>What the rows read and write the settings of.</summary>
    private IConfiguration Configuration => session.Configuration;

    /// <summary>The row classes made for this menu, each once, by what the generated list makes it by (<see cref="SettingsRowClasses"/>).</summary>
    private readonly Dictionary<Func<ISettingsRows>, ISettingsRows> _made = [];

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

    /// <summary>
    /// The row of <paramref name="setting"/>, by what it is: on or off, a level or a choice. Its words are named for it,
    /// <c>menu_</c> and its name in small letters (<c>menu_fast_elevators</c>), and a choice's as <see cref="ChoiceWords"/> names them.
    /// </summary>
    /// <param name="setting">A setting a <see cref="ConfigurationAttribute"/> made.</param>
    public OptionsRow Of(ConfiguredSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        string own = World.PlacedKind.SnakeCase(setting.Name), name = $"menu_{own}";
        OptionsRow row = setting switch
        {
            SwitchSetting on => Toggle(name, () => on.Read(Configuration), now => on.Write(Configuration, now)),
            LevelSetting level => new(Words(name), () => $"{level.Read(Configuration)}", by => level.Write(Configuration, level.Read(Configuration) + by * level.Step),
                Level: () => (level.Read(Configuration) - level.Min) / (float)(level.Max - level.Min), About: About(name)),
            ChoiceSetting choice => new(Words(name), () => ChoiceWords(own, choice.Read(Configuration)),
                by => choice.Write(Configuration, Choices.Stepped(choice.Read(Configuration), choice.Choices, by)), About: About(name)),
            _ => throw new ArgumentException($"There is no row for a {setting.GetType().Name}.", nameof(setting)),
        };
        (Func<bool> differs, Action restores) = setting switch
        {
            SwitchSetting on => PutBack(on.Read, on.Write),
            LevelSetting level => PutBack(level.Read, level.Write),
            ChoiceSetting choice => PutBack(choice.Read, choice.Write),
            _ => throw new ArgumentException($"There is no row for a {setting.GetType().Name}.", nameof(setting)),
        };
        return row with { Differs = differs, Restores = restores };
    }

    /// <summary>
    /// The row of <paramref name="setting"/> by what it is (<see cref="Of"/>), for a setting whose attribute names no row class:
    /// held while play is held to the game's own where it changes play (<see cref="ConfiguredSetting.ChangesPlay"/>), showing
    /// then what the game's own has, as it does nothing whatever it is set to; and where it is kept as what it leaves out
    /// (<see cref="ConfiguredSetting.Inverted"/>), named and shown as what there is, on where the setting is off, so that none
    /// has to be read twice over.
    /// </summary>
    /// <param name="setting">A setting a row is made for by what it is.</param>
    public OptionsRow KindRow(ConfiguredSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        OptionsRow row = Of(setting);
        if (setting.ChangesPlay)
        {
            Func<bool> isOn = row.IsOn ?? throw new ArgumentException($"\"{setting.Path}\" changes play and is not on or off.", nameof(setting));
            bool Held() => session.Definition.HoldsPlayToItsOwn(session);
            bool Allowed() => isOn() && !Held();
            row = row with { Shows = () => OnOff(Allowed()), IsOn = Allowed, Locked = Held, HeldWhy = WordsIfHad(HeldByPlay) };
        }

        if (!setting.Inverted)
            return row;
        Func<bool> shown = row.IsOn ?? throw new ArgumentException($"\"{setting.Path}\" is kept as what it leaves out and is not on or off.", nameof(setting));
        string name = $"menu_{World.PlacedKind.SnakeCase(setting.Name["No".Length..])}";
        bool IsOn() => !shown();
        return row with { Name = Words(name), About = About(name), Shows = () => OnOff(IsOn()), IsOn = IsOn };
    }

    /// <summary>Whether a setting is other than a new player has it, asked anew each time, and what puts it back.</summary>
    /// <param name="read">Reads the setting from a configuration.</param>
    /// <param name="write">Writes it to one.</param>
    private (Func<bool> Differs, Action Restores) PutBack<T>(Func<IConfiguration, T> read, Action<IConfiguration, T> write)
    {
        T first = read(new ConfigurationRoot([], static (key, value) => (key, value)));
        return (() => !EqualityComparer<T>.Default.Equals(read(Configuration), first), () => write(Configuration, first));
    }

    /// <summary>The name of the page of the category <paramref name="category"/>, which is the name of its heading's words: <c>menu_</c> and its name in small letters.</summary>
    /// <param name="category">The category's name, as the settings' paths give it.</param>
    public static string PageOf(string category) => $"menu_{World.PlacedKind.SnakeCase(category)}";

    /// <summary>
    /// The pages of every category in the menu laid out as <paramref name="layout"/>, as the attributes place the settings,
    /// the placed rows and the categories, and the pages those rows' classes have of their own. The categories' come first:
    /// the first pages in their order, then those opened from another. Each holds, in their order: the rows of each setting
    /// placed on it but those placed on none (<see cref="ConfiguredSetting.Unlisted"/>), made by the class its attribute names
    /// (<see cref="SettingsRowClasses.Of"/>) or by its kind (<see cref="KindRow"/>); the rows of each placed row
    /// (<see cref="SettingsRowClasses.In"/>); and a row that opens each category opened from it that has rows. Each is in its
    /// group and a sub-item where its place says. A page says what its rows' classes say (<see cref="ISettingsRows.Notice"/>),
    /// and is dressed as its category says: its rows shown in the room, the column its settings stand in, and the room's name
    /// under its heading. A page is left with no rows where it has none. A page a row class has of its own is opened from the
    /// page the row stands on, where it says none.
    /// </summary>
    /// <param name="layout">The layout, by the name the attributes give it; null for the places every layout takes.</param>
    /// <param name="menu">The menu the rows are made for.</param>
    public OptionsPage[] CategoryPages(string? layout, SettingsRowsContext menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ConfiguredSetting[] listed = [.. ConfiguredSettings.All.Where(setting => !setting.Unlisted)];
        PlacedRows[] placedRows = [.. SettingsRowClasses.In(layout)];

        // Every category a setting or a placed row stands in or that is placed, and every one those are opened from.
        var names = new SortedSet<string>(StringComparer.Ordinal);
        void Add(string name)
        {
            if (names.Add(name) && ConfiguredSettings.CategoryIn(name, layout).Within is { } within)
                Add(within);
        }

        foreach (ConfiguredSetting setting in listed)
            Add(setting.PlaceIn(layout).Category);
        foreach (PlacedRows placed in placedRows)
            Add(placed.Place.Category);
        foreach (SettingCategory category in ConfiguredSettings.Categories)
            Add(category.Name);

        List<OptionsPage> owned = [];
        var made = new Dictionary<string, OptionsPage>(StringComparer.Ordinal);
        OptionsPage Made(string name)
        {
            if (made.TryGetValue(name, out OptionsPage? page))
                return page;
            SettingCategory category = ConfiguredSettings.CategoryIn(name, layout);
            SettingsRowsContext here = menu with { Layout = layout, Page = PageOf(name), Setting = null };
            List<(int Order, OptionsRow[] Rows)> rows = [];
            List<string> notices = [];
            void Take(ISettingsRows? rowsClass, SettingsRowsContext context, SettingPlace place, Func<OptionsRow[]> byKind)
            {
                rows.Add((place.Order, InPlace(rowsClass?.Rows(context) ?? byKind(), place.Group, place.Sub)));
                if (rowsClass is null)
                    return;
                owned.AddRange(rowsClass.Pages(context).Select(own => own.Within is null ? own with { Within = context.Page } : own));
                if (rowsClass.Notice(context) is { } notice)
                    notices.Add(notice);
            }

            foreach (ConfiguredSetting setting in listed.Where(setting => setting.PlaceIn(layout).Category == name))
            {
                SettingsRowsContext context = here with { Setting = setting };
                Take(SettingsRowClasses.Of(setting, layout) is { } named ? Class(named.Made) : null, context, setting.PlaceIn(layout),
                    () => [KindRow(setting)]);
            }

            foreach (PlacedRows placed in placedRows.Where(placed => placed.Place.Category == name))
                Take(Class(placed.Made), here, placed.Place, static () => []);

            foreach (string opened in names.Where(other => ConfiguredSettings.CategoryIn(other, layout).Within == name))
            {
                OptionsPage under = Made(opened);
                if (under.Rows.Length == 0)
                    continue;
                SettingCategory at = ConfiguredSettings.CategoryIn(opened, layout);
                rows.Add((at.Order, InPlace([Opener(under.Name)], at.Group, at.Sub)));
            }

            OptionsRow[] ordered = [.. rows.OrderBy(each => each.Order).SelectMany(each => each.Rows)];
            page = new OptionsPage(PageOf(name), Words(PageOf(name)), category.ShowsInRoom ? [.. ordered.Select(row => row with { ShowsInRoom = true })] : ordered,
                category.Within is { } within ? PageOf(within) : null, Subheading: category.NamesRoom && menu.Room.Length > 0 ? menu.Room : null,
                Notice: notices.Count > 0 ? string.Join(" ", notices) : null, Grouped: category.Grouped)
            {
                Category = name, ShownAlone = category.ShownAlone, ValueColumn = category.Values,
            };
            made[name] = page;
            return page;
        }

        foreach (string name in names)
            Made(name);
        return
        [
            .. names.Select(name => (Name: name, Place: ConfiguredSettings.CategoryIn(name, layout)))
                .OrderBy(each => each.Place.Within is null ? 0 : 1).ThenBy(each => each.Place.Order).Select(each => made[each.Name]),
            .. owned,
        ];
    }

    /// <summary>
    /// The row class <paramref name="made"/> makes, one of the generated list's (<see cref="SettingsRowClasses"/>), made for this
    /// menu the first time and handed the session's services; each entry of the list makes its own.
    /// </summary>
    /// <param name="made">Makes the class.</param>
    private ISettingsRows Class(Func<ISettingsRows> made)
    {
        if (_made.TryGetValue(made, out ISettingsRows? rows))
            return rows;
        rows = made();
        session.Hand(rows);
        _made[made] = rows;
        return rows;
    }

    /// <summary>
    /// RENDERER, <paramref name="setting"/>'s row, what the game is drawn with from its next start, stepped through AUTO and
    /// the renderers this machine's game offers; and under it IN USE, what it is drawn with now. A game's row class of the
    /// setting is made of these and what is its own.
    /// </summary>
    /// <param name="setting">RENDERER, the setting the class is the rows of.</param>
    /// <param name="stepped">Called once it is stepped, as a menu whose rows go by it lays its page out again; null for nothing.</param>
    public OptionsRow[] Renderer(ConfiguredSetting setting, Action? stepped = null)
    {
        ArgumentNullException.ThrowIfNull(setting);
        var choice = setting as ChoiceSetting ?? throw new ArgumentException($"\"{setting.Path}\" is no choice, as RENDERER is.", nameof(setting));
        return
        [
            Of(choice) with
            {
                Changes = by =>
                {
                    choice.Write(Configuration, StandardSettings.SteppedRenderer(choice.Read(Configuration), by));
                    stepped?.Invoke();
                },
            },
            new(Words("menu_in_use"), () => ChoiceWords("renderer", StandardSettings.NameOf(Core.Renderer.Running)
                ?? throw new InvalidOperationException($"The game is drawn with {Core.Renderer.Running}, which RENDERER names none of.")), Sub: true,
                About: About("menu_in_use")),
        ];
    }

    /// <summary>
    /// <paramref name="rows"/>, one setting's or the row that opens a category, in the group whose words are named
    /// <paramref name="group"/>, where the game's text has them, and the first a sub-item where <paramref name="sub"/>.
    /// </summary>
    private OptionsRow[] InPlace(OptionsRow[] rows, string? group, bool sub)
    {
        string? heading = group is not null && session.Text.Has(group) ? Words(group) : null;
        return [.. rows.Select((row, at) => row with { Group = heading ?? row.Group, Sub = row.Sub || (at == 0 && sub) })];
    }
}
