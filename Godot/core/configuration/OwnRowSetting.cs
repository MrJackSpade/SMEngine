namespace Engine.Configuration;

/// <summary>
/// A setting no row is made for by what it is: text of any kind, what may be none, and values by name. It is placed as every
/// setting is, and the game makes its row (<see cref="Ui.OptionRows.CategoryPages"/>).
/// </summary>
/// <param name="Path">Its path.</param>
public sealed record OwnRowSetting(string Path) : ConfiguredSetting(Path);
