using Engine.Configuration;

namespace Engine.Ui;

/// <summary>
/// The rows of a sub-item of the lighting, held while ENABLE LIGHTS is off and saying why (<see cref="OptionRows.HeldByLights"/>),
/// as the darkness, the effects in depth and a game's own may be.
/// </summary>
public abstract partial class LitRows : SettingsRows
{
    /// <summary>ENABLE LIGHTS, which holds the lighting's sub-items while it is off.</summary>
    [Configuration("Lighting:EnableLights")]
    private partial bool Lights { get; }

    /// <summary>Whether the lights are off, which holds the row.</summary>
    protected bool LightsOff() => !Lights;

    /// <summary><paramref name="row"/>, the setting's own by its kind, held while the lights are off, saying why.</summary>
    /// <param name="row">The row.</param>
    protected OptionsRow HeldByLights(OptionsRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row with { Locked = LightsOff, HeldWhy = Make.WordsIfHad(OptionRows.HeldByLights) };
    }
}

/// <summary>The darkness, a sub-item of the lighting: held at none while the lights are off.</summary>
[SettingRows("Lighting:Darkness")]
public sealed class DarknessRows : LitRows
{
    /// <inheritdoc/>
    protected override OptionsRow[] MadeRows()
    {
        OptionsRow row = Make.Of(Setting);
        return [HeldByLights(row) with { Shows = () => LightsOff() ? "0" : row.Shows(), Level = () => LightsOff() ? 0 : row.Level!() }];
    }
}

/// <summary>The effects in depth, a sub-item of the lighting, which lights them: held off while the lights are off.</summary>
[SettingRows("Lighting:3dEffects")]
public sealed class Effects3DRows : LitRows
{
    /// <inheritdoc/>
    protected override OptionsRow[] MadeRows()
    {
        OptionsRow row = Make.Of(Setting);
        bool IsOn() => !LightsOff() && row.IsOn!();
        return [HeldByLights(row) with { Shows = () => Make.OnOff(IsOn()), IsOn = IsOn }];
    }
}
