using Engine.Configuration;
using Engine.Core;
using Engine.Ui;

namespace Engine.Tests.Core;

/// <summary>
/// Checks of the settings <see cref="ConfigurationAttribute"/>s make: read by the properties as they stand, one setting
/// read by several, a number kept between its ends, and each made a menu's row by what it is.
/// </summary>
public sealed partial class ConfiguredSettingsChecks
{
    /// <summary>A choice of <see cref="Reader"/>'s.</summary>
    public enum Shade
    {
        /// <summary>The first.</summary>
        Light,

        /// <summary>The other, its default.</summary>
        Dark,
    }

    /// <summary>A class no part of Godot makes, which reads a setting of each kind.</summary>
    private sealed partial class Reader(IConfiguration configuration)
    {
        private IConfiguration Configuration { get; } = configuration;

        [Configuration("Checked:LampLit", Default = true, Unlisted = true)]
        public partial bool LampLit { get; }

        [Configuration("Checked:Brightness", Key = "Kept:Elsewhere:Light", Default = 30, Min = 10, Max = 50, Step = 5, Unlisted = true)]
        public partial int Brightness { get; }

        [Configuration("Checked:Shade", Default = Shade.Dark, Unlisted = true)]
        public partial Shade Shade { get; }
    }

    /// <summary>Another that reads one of the same settings, and says nothing of it.</summary>
    private sealed partial class OtherReader(IConfiguration configuration)
    {
        private IConfiguration Configuration { get; } = configuration;

        [Configuration("Checked:Brightness")]
        public partial int HowBright { get; }
    }

    /// <summary>Each property is its setting's default until it is set, and then always as it was last set, in every class that reads it.</summary>
    [Check]
    public void APropertyIsItsSettingAsItNowStands()
    {
        var values = new Dictionary<string, string>();
        var root = new ConfigurationRoot(values, static (key, value) => (key, value));
        var reader = new Reader(root);
        var other = new OtherReader(root);
        Expect.True(reader.LampLit, "on by default");
        Expect.Equal(30, reader.Brightness);
        Expect.Equal(30, other.HowBright);
        Expect.Equal(Shade.Dark, reader.Shade);

        // What gives no key is kept by its class's full name and its own; what gives one, by that.
        const string own = "Engine.Tests.Core.ConfiguredSettingsChecks.Reader";
        root[$"{own}:LampLit"] = "false";
        root["Kept:Elsewhere:Light"] = "45";
        root[$"{own}:Shade"] = "Light";
        Expect.False(reader.LampLit, "set off");
        Expect.Equal(45, reader.Brightness);
        Expect.Equal(45, other.HowBright);
        Expect.Equal(Shade.Light, reader.Shade);

        root["Kept:Elsewhere:Light"] = "900";
        Expect.Equal(50, reader.Brightness);
    }

    /// <summary>Each setting's row is made by what it is, and its steps set what the properties read, no further than a number's ends.</summary>
    [Check]
    public void ASettingsRowIsMadeByWhatItIs()
    {
        using var game = new StandInGame();
        game.Assets.With("languages/english.json", """
            { "hello": "HELLO", "ask": "REALLY?", "menu_on": "ON", "menu_off": "OFF", "menu_lamp_lit": "LAMP",
              "menu_brightness": "BRIGHTNESS", "menu_about_brightness": "HOW BRIGHT.", "menu_shade": "SHADE", "menu_shade_light": "PALE", "menu_shade_dark": "DEEP" }
            """);
        var reader = new Reader(game.Session.Configuration);
        var make = new OptionRows(game.Session);
        OptionsRow[] rows = [make.Of(ConfiguredSettings.At("Checked:Brightness")), make.Of(ConfiguredSettings.At("Checked:LampLit")), make.Of(ConfiguredSettings.At("Checked:Shade"))];
        Expect.Equal("BRIGHTNESS 30, LAMP ON, SHADE DEEP", string.Join(", ", rows.Select(row => $"{row.Name} {row.Shows()}")));
        OptionsRow brightness = rows[0], lamp = rows[1], shade = rows[2];
        Expect.Equal("HOW BRIGHT.", brightness.About);
        Expect.Equal(0.5f, brightness.Level!());

        lamp.Changes!(1);
        shade.Changes!(1);
        brightness.Changes!(1);
        Expect.False(reader.LampLit, "stepped off");
        Expect.Equal(Shade.Light, reader.Shade);
        Expect.Equal(35, reader.Brightness);
        for (int step = 0; step < 9; step++)
            brightness.Changes(1);
        Expect.Equal(50, reader.Brightness);
        Expect.Equal("BRIGHTNESS 50, LAMP OFF, SHADE PALE", string.Join(", ", rows.Select(row => $"{row.Name} {row.Shows()}")));
    }
}
