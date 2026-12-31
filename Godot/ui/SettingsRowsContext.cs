using Engine.Configuration;
using Engine.Core;

namespace Engine.Ui;

/// <summary>
/// What a setting's rows, or a placed row's, are made with (<see cref="ISettingsRows"/>): the menu, and where in it they stand.
/// </summary>
/// <param name="Menu">The menu of settings.</param>
public sealed record SettingsRowsContext(ISettingsMenu Menu)
{
    /// <summary>The setting the rows are of; null for a placed row that is no setting.</summary>
    public ConfiguredSetting? Setting { get; init; }

    /// <summary>The layout the menu is laid out in, by the name the attributes give it; null for the places every layout takes.</summary>
    public string? Layout { get; init; }

    /// <summary>The name of the page the rows stand on.</summary>
    public string Page { get; init; } = "";

    /// <summary>The game.</summary>
    public GameSession Session => Menu.Session;

    /// <summary>What makes the menu's rows.</summary>
    public OptionRows Make => Menu.Make;

    /// <summary>The name of the room played beneath the menu; empty for none.</summary>
    public string Room => Menu.Room;
}
