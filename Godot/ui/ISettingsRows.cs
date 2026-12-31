namespace Engine.Ui;

/// <summary>
/// What makes the rows of one setting whose row does more than its kind, or of one placed row that is no setting, in a menu
/// of settings: named by the setting's <see cref="Configuration.ConfigurationAttribute.Row"/> or placed by a
/// <see cref="Configuration.ConfigurationRowAttribute"/>, and made by the generator with <c>new</c>, once a menu, the session's
/// services handed to it (<see cref="Core.ITakes{TService}"/>). The menu holds no list of them: it asks each for its rows where
/// its attribute places it (<see cref="OptionRows.CategoryPages"/>).
/// </summary>
public interface ISettingsRows
{
    /// <summary>The rows, its own first, in their order; none where they are not offered on this machine.</summary>
    /// <param name="menu">The menu and where the rows stand in it.</param>
    OptionsRow[] Rows(SettingsRowsContext menu);

    /// <summary>The pages that belong to these rows alone, as one a row of them opens; each without a page it is opened from is opened from the page the rows stand on.</summary>
    /// <param name="menu">The menu and where the rows stand in it.</param>
    OptionsPage[] Pages(SettingsRowsContext menu) => [];

    /// <summary>What the page the rows stand on says above its rows while it applies; null for nothing.</summary>
    /// <param name="menu">The menu and where the rows stand in it.</param>
    string? Notice(SettingsRowsContext menu) => null;
}
