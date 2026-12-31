namespace Engine.Configuration;

/// <summary>Where a setting's row stands in a menu, as its <see cref="ConfigurationAttribute"/> says.</summary>
/// <param name="Layout">The menu laid out another way it is the place in; null for the setting's own place.</param>
/// <param name="Category">The category whose page it stands on.</param>
/// <param name="Order">Where it stands among that page's rows, the least first.</param>
/// <param name="Group">The name of the words of the group it stands in; null for none.</param>
/// <param name="Sub">Whether it is a sub-item of the row above it.</param>
public sealed record SettingPlace(string? Layout, string Category, int Order, string? Group, bool Sub);
