using Engine.Configuration;
using Engine.Core;

namespace Engine.Ui;

/// <summary>
/// The rows of one setting, or one placed row, as most are made (<see cref="ISettingsRows"/>): asked of with the menu, and
/// reading what it shows through <see cref="ConfigurationAttribute"/> properties of its own, which read the session's
/// configuration. A row made here asks the menu each time it is shown or stepped, as the menu it was last made for.
/// </summary>
public abstract class SettingsRows : ISettingsRows
{
    /// <summary>The menu and where the rows stand in it, as last asked; an error before the first.</summary>
    protected SettingsRowsContext Context => _context ?? throw new InvalidOperationException($"{GetType().Name} was asked for nothing yet.");

    private SettingsRowsContext? _context;

    /// <summary>The menu, whose book of pages the rows work.</summary>
    protected ISettingsMenu Menu => Context.Menu;

    /// <summary>The game.</summary>
    protected GameSession Session => Context.Session;

    /// <summary>What the rows' own settings are read from: the session's.</summary>
    protected IConfiguration Configuration => Context.Session.Configuration;

    /// <summary>What makes rows.</summary>
    protected OptionRows Make => Context.Make;

    /// <summary>The setting the rows are of; an error for a placed row that is no setting.</summary>
    protected ConfiguredSetting Setting => Context.Setting ?? throw new InvalidOperationException($"{GetType().Name} is the rows of no setting.");

    /// <summary>The game's words named <paramref name="name"/>, in the player's language.</summary>
    /// <param name="name">The name of the words.</param>
    protected string Words(string name) => Session.Text.Get(name);

    /// <inheritdoc/>
    public OptionsRow[] Rows(SettingsRowsContext menu)
    {
        _context = menu ?? throw new ArgumentNullException(nameof(menu));
        return MadeRows();
    }

    /// <inheritdoc/>
    public OptionsPage[] Pages(SettingsRowsContext menu)
    {
        _context = menu ?? throw new ArgumentNullException(nameof(menu));
        return MadePages();
    }

    /// <inheritdoc/>
    public string? Notice(SettingsRowsContext menu)
    {
        _context = menu ?? throw new ArgumentNullException(nameof(menu));
        return NoticeNow();
    }

    /// <summary>The rows, made with <see cref="Context"/>.</summary>
    protected abstract OptionsRow[] MadeRows();

    /// <summary>The pages of these rows alone; none.</summary>
    protected virtual OptionsPage[] MadePages() => [];

    /// <summary>What the page says while it applies; nothing.</summary>
    protected virtual string? NoticeNow() => null;
}
