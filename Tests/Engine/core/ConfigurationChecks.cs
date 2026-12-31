using Engine.Configuration;
using Engine.Core;
using Engine.Tests.Content;
using Engine.World;

namespace Engine.Tests.Core;

/// <summary>
/// Checks of the player's configuration (#5253): a group of settings read as its section, each setting its default where
/// none is held; written with only what it changes; a value that cannot be one of its setting's passed over; a group read
/// kept until a value is set; the names kept before moved once; and the configuration kept with the options, which
/// neither beginning a game nor loading one changes.
/// </summary>
public sealed partial class ConfigurationChecks
{
    /// <summary>A choice of <see cref="Sample"/>'s.</summary>
    public enum Shade
    {
        /// <summary>The first, its default.</summary>
        Light,

        /// <summary>The other.</summary>
        Dark,
    }

    /// <summary>A group of settings of each kind the configuration holds.</summary>
    [SettingsGroup]
    public sealed partial record Sample
    {
        /// <summary>On by default.</summary>
        public bool Flag { get; init; } = true;

        /// <summary>A whole number, none by default.</summary>
        public int Number { get; init; }

        /// <summary>Text, none by default.</summary>
        public string? Text { get; init; }

        /// <summary>A choice.</summary>
        public Shade Shade { get; init; }

        /// <summary>Values by their paths beneath it.</summary>
        public IReadOnlyDictionary<string, string> Places { get; init; } = new Dictionary<string, string>();
    }

    /// <summary>A group every game has, which a game's own is made from.</summary>
    [SettingsGroup]
    public partial record Shared
    {
        /// <summary>A whole number, none by default.</summary>
        public int Number { get; init; }
    }

    /// <summary>A game's group, made from <see cref="Shared"/>: its settings, and one of its own.</summary>
    [SettingsGroup]
    public sealed partial record Own : Shared
    {
        /// <summary>The game's own setting, off by default.</summary>
        public bool Flag { get; init; }
    }

    /// <summary>A configuration over some values, none of them kept by a former name.</summary>
    /// <param name="values">The values by their paths, which it reads and writes in place.</param>
    private static ConfigurationRoot Root(Dictionary<string, string> values) => new(values, static (key, value) => (key, value));

    /// <summary>A group made from another is its section: each is read from it and writes its own changes to it, and one written is seen by the other.</summary>
    [Check]
    public void AGroupMadeFromAnotherIsKeptInItsSection()
    {
        var values = new Dictionary<string, string> { ["Shared:Number"] = "7", ["Shared:Flag"] = "true" };
        ConfigurationRoot root = Root(values);
        Expect.Equal(7, root.Get<Shared>().Number);
        Own own = root.Get<Own>();
        Expect.Equal(7, own.Number);
        Expect.True(own.Flag, "the game's own setting is read from the same section");

        root.Update<Shared>(group => group with { Number = 9 });
        Expect.Equal(9, root.Get<Own>().Number);
        root.Update<Own>(group => group with { Flag = false });
        Expect.Equal("9", values["Shared:Number"]);
        Expect.Equal("false", values["Shared:Flag"]);
        Expect.False(values.Keys.Any(key => key.StartsWith("Own:", StringComparison.Ordinal)), "nothing is kept under the game's record's own name");
    }

    /// <summary>A group has the values of its own section, each as its kind, and its own defaults for the rest; another section's are not its.</summary>
    [Check]
    public void AGroupIsItsSectionWithEachSettingsDefaultWhereNoneIsHeld()
    {
        Sample read = Root(new() { ["Sample:Number"] = "7", ["Sample:Shade"] = "Dark", ["Sample:Places:a:b"] = "1", ["Other:Number"] = "9" }).Get<Sample>();
        Expect.True(read.Flag, "the flag is its default");
        Expect.Equal(7, read.Number);
        Expect.True(read.Text is null, "no text");
        Expect.Equal(Shade.Dark, read.Shade);
        Expect.Equal("1", read.Places["a:b"]);
        Expect.Equal(9, Root(new() { ["Other:Number"] = "9" }).GetValue("Other:Number", 0));
    }

    /// <summary>Two settings changed write two values and no default, and one taken out of a group's dictionary is taken out of the values.</summary>
    [Check]
    public void AGroupIsWrittenWithOnlyWhatItChanges()
    {
        var values = new Dictionary<string, string>();
        ConfigurationRoot configuration = Root(values);
        configuration.Update<Sample>(sample => sample with { Number = 3, Places = new Dictionary<string, string> { ["x"] = "y" } });
        Expect.Equal(2, values.Count);
        Expect.Equal("3", values["Sample:Number"]);
        Expect.Equal("y", values["Sample:Places:x"]);
        Expect.False(values.ContainsKey("Sample:Flag"), "a setting left as its default is not written");
        configuration.Update<Sample>(sample => sample with { Places = new Dictionary<string, string>() });
        Expect.False(values.ContainsKey("Sample:Places:x"), "a value taken from a dictionary is taken from the configuration");
    }

    /// <summary>A flag, a number and a choice given as some other word are each taken away and told of, the setting its default, and the others of the group as they are held.</summary>
    [Check]
    public void AValueThatCannotBeReadIsPassedOver()
    {
        foreach ((string key, string value, string used) in new[] { ("Sample:Flag", "maybe", "true"), ("Sample:Number", "seven", "0"), ("Sample:Shade", "Grey", "Light") })
        {
            var values = new Dictionary<string, string> { [key] = value, ["Sample:Text"] = "kept" };
            ConfigurationRoot configuration = Root(values);
            Expect.Equal(new Sample { Text = "kept" } with { Places = configuration.Get<Sample>().Places }, configuration.Get<Sample>(), $"with {key} \"{value}\"");
            Expect.Equal(new PassedOverSetting(key, value, used), configuration.PassedOver.Single());
            Expect.False(values.ContainsKey(key), $"{key} is no longer held");
        }
    }

    /// <summary>A group read twice is the one object, and is read anew once a value of it is set.</summary>
    [Check]
    public void AGroupReadIsKeptUntilAValueIsSet()
    {
        ConfigurationRoot configuration = Root([]);
        Sample first = configuration.Get<Sample>();
        Expect.True(ReferenceEquals(first, configuration.Get<Sample>()), "read again, it is the same");
        configuration["Sample:Number"] = "4";
        Expect.Equal(4, configuration.Get<Sample>().Number);
    }

    /// <summary>A value under a former name is its setting's now, one of a setting there is no more is dropped, and neither name is left among the values.</summary>
    [Check]
    public void AValueKeptByAFormerNameIsMovedOnce()
    {
        var values = new Dictionary<string, string> { ["old"] = "5", ["gone"] = "off", ["Sample:Text"] = "kept" };
        var configuration = new ConfigurationRoot(values, static (key, value) => key switch
        {
            "old" => ("Sample:Number", value),
            "gone" => null,
            _ => (key, value),
        });
        Expect.Equal(5, configuration.Get<Sample>().Number);
        Expect.Equal("kept", configuration.Get<Sample>().Text);
        Expect.False(values.ContainsKey("old") || values.ContainsKey("gone"), "the former names are gone");
    }

    /// <summary>A setting changed after a save was made is as changed when the game begins again and when that save is loaded.</summary>
    [Check]
    public void NeitherBeginningAGameNorLoadingASaveChangesTheConfiguration()
    {
        using var game = new StandInGame();
        GameSession session = game.Session;
        session.Configuration["Sample:Flag"] = "false";
        SaveData save = SaveData.Capture(session, "b", "West");

        session.Configuration["Sample:Flag"] = "true";
        session.BeginAgain();
        Expect.True(session.Configuration.Get<Sample>().Flag, "beginning again");
        save.ApplyTo(session);
        Expect.True(session.Configuration.Get<Sample>().Flag, "loading a save");
        session.Player.Free();
    }

    /// <summary>A setting changed is read back from the options' file once the options are saved.</summary>
    [Check]
    public void TheConfigurationIsKeptInTheOptionsFile()
    {
        using var assets = new TempAssets();
        string file = Path.Combine(assets.Folder, "options.json");
        Options options = Options.Load(file, new Dictionary<string, List<string>>());
        options.ConfigurationOf(static (key, value) => (key, value)).Update<Sample>(sample => sample with { Number = 30 });
        options.Save();

        Options read = Options.Load(file, new Dictionary<string, List<string>>());
        Expect.Equal(30, read.ConfigurationOf(static (key, value) => (key, value)).Get<Sample>().Number);
    }
}
