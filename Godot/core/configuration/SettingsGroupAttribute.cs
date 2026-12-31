namespace Engine.Configuration;

/// <summary>
/// Marks a partial record as a group of settings written by hand, whose public properties that are set are its settings,
/// each with its default as its initial value: the configuration generator makes it an <see cref="ISettingsGroup{TSelf}"/>.
/// The records of the settings <see cref="ConfigurationAttribute"/> properties read are written by the generator and need
/// no mark.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SettingsGroupAttribute : Attribute;
