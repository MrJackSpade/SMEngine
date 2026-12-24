using Engine.Configuration;
using Engine.Input;
using Godot;
using Engine.Json;

namespace Engine.Core;

/// <summary>
/// The player's settings: which buttons stand for which control, and the game's own settings. They are kept in one
/// plain text file outside any save slot, one set shared by every saved game, which holds none of them (#4647), and do
/// not change during an update. A control is what the player's keys and controller's buttons are bound to
/// (<see cref="Bindings"/>), by name: an action's own, of the action's name, or another a scheme keeps an input's
/// buttons under (<see cref="ControlScheme.SharedNameOf"/>).
/// </summary>
/// <remarks>
/// The file is written as it was before the game wrote its own JSON (#4793), with names as the code declares them, so
/// that the options players hold read as they did. A value an older file lacks is read as missing, and a value an older
/// file holds that the game no longer has is passed over.
/// </remarks>
[JsonSerializable]
[JsonNaming(JsonCase.Pascal)]
[JsonTolerant]
[Engine.Shared.NotForMods("The player's options.")]
public sealed partial class Options
{
    /// <summary>The file the options were loaded from; empty when they were not loaded from one.</summary>
    private string _file = "";

    /// <summary>
    /// The game's own settings, kept: values by their paths as text, shared by every game. Read and written through the
    /// configuration alone (<see cref="ConfigurationOf"/>, #5253).
    /// </summary>
    public Dictionary<string, string> Settings => KeptSettings ??= [];

    /// <summary>The configuration made of <see cref="Settings"/>, once; not kept in the file.</summary>
    [JsonIgnore]
    private Configuration.ConfigurationRoot? Configured { get; set; }

    /// <summary>
    /// The player's configuration: <see cref="Settings"/>, read and written as the configuration, one for these options,
    /// each value kept as it was before the configuration was read as <paramref name="formerly"/> answers (#5253).
    /// </summary>
    /// <param name="formerly">
    /// Given a key and its value as kept, answers what they are now, or null to take the value away. It is asked once, as
    /// the configuration is made; one given on a later call is not used.
    /// </param>
    public Configuration.IConfiguration ConfigurationOf(Func<string, string, (string Key, string Value)?> formerly) =>
        Configured ??= new Configuration.ConfigurationRoot(Settings, formerly);

    /// <summary>The settings as the file keeps them: missing from a file older than v1.2.0.</summary>
    [JsonName("Settings")]
    private Dictionary<string, string>? KeptSettings { get; set; }

    /// <summary>
    /// Names a game keeps with the options for a scheme of its own that keeps its inputs' buttons under names other than
    /// theirs (<see cref="ControlScheme.SharedNameOf"/>): by the input's name, the name its buttons are under. The
    /// options keep them and read none of them.
    /// </summary>
    [JsonIgnore]
    public Dictionary<string, string> Controls
    {
        get => KeptControls ??= [];
        set => KeptControls = value;
    }

    /// <summary>The controls as the file keeps them: missing from a file something else wrote that holds settings alone, as a launcher's (#4876).</summary>
    [JsonName("Controls")]
    private Dictionary<string, string>? KeptControls { get; set; }

    /// <summary>
    /// The buttons bound to each control, by the control's name. A keyboard key is written "key:" and its name, such
    /// as "key:Space"; a controller's face button "face:" and where it lies, Godot's numbers for the places, 0 at the
    /// bottom, 1 to the right, 2 to the left and 3 at the top (<see cref="FaceButton"/>); any other controller button
    /// "pad:" and its number, or "raw:" and the controller's own number for one that comes by it alone
    /// (<see cref="RawButtons"/>); a controller's axis pushed one way "axis:", its
    /// number and "+" or "-", such as "axis:5+", which is how a trigger, a stick or a pad that reports itself as axes
    /// is bound. A controller's binding holds for whichever controller is used. A control's standard buttons are a
    /// key and a controller's button, so that either works, and for the player's directions the left stick as well;
    /// one the player has set has the one button they pressed. A face button bound before #4896 is written "pad:" and
    /// the number Godot gave it (<see cref="IsOldFaceButton"/>): it is read as it was, never written again, and shown
    /// as nothing until the player binds that control again.
    /// </summary>
    public Dictionary<string, List<string>> Bindings => KeptBindings ??= [];

    /// <summary>The bindings as the file keeps them: missing from a file something else wrote that holds settings alone, as a launcher's (#4876).</summary>
    [JsonName("Bindings")]
    private Dictionary<string, List<string>>? KeptBindings { get; set; }

    /// <summary>
    /// The buttons of each control scheme that has buttons of its own (<see cref="InputMapping"/>), by the scheme's name and
    /// its inputs' names, each written as <see cref="Bindings"/> writes it.
    /// </summary>
    public Dictionary<string, Dictionary<string, List<string>>> SchemeBindings => KeptSchemeBindings ??= [];

    /// <summary>The schemes' buttons as the file keeps them: missing from a file older than v2.1.0.</summary>
    [JsonName("SchemeBindings")]
    private Dictionary<string, Dictionary<string, List<string>>>? KeptSchemeBindings { get; set; }

    /// <summary>
    /// The layouts the player made for controllers that report their controls wrongly (#4753), each by the id of the
    /// controller's kind (<see cref="ControllerInput.IdOf"/>): each control of the standard controller, by its binding, and what
    /// of the controller as Godot gives it gives that control. A controller with a layout is read through it
    /// (<see cref="ControllerInput"/>).
    /// </summary>
    public Dictionary<string, Dictionary<string, PadSource>> Layouts => KeptLayouts ??= [];

    /// <summary>The layouts as the file keeps them: missing from a file older than v1.3.0.</summary>
    [JsonName("Layouts")]
    private Dictionary<string, Dictionary<string, PadSource>>? KeptLayouts { get; set; }

    /// <summary>
    /// What the player said the face buttons of each kind of controller are labelled (<see cref="FaceLabels"/>), by
    /// the id of the controller's kind (<see cref="ControllerInput.IdOf"/>) and the labels' name; a kind not in it takes
    /// the default (<see cref="FaceLabels.Default"/>). The labels decide which button the menus confirm on and which
    /// glyphs show (<see cref="FaceButtons"/>).
    /// </summary>
    public Dictionary<string, string> LabelsByKind => KeptFaceLabels ??= [];

    /// <summary>The face buttons' labels as the file keeps them: missing from a file older than this.</summary>
    [JsonName("FaceLabels")]
    private Dictionary<string, string>? KeptFaceLabels { get; set; }

    /// <summary>What the player has said the face buttons of the kind of controller <paramref name="id"/> are labelled, the default among them.</summary>
    /// <param name="id">The id of the controller's kind (<see cref="ControllerInput.IdOf"/>).</param>
    public FaceLabels ChosenLabels(string id) => FaceButtons.Parse(LabelsByKind.GetValueOrDefault(id));

    /// <summary>Says the face buttons of the kind of controller <paramref name="id"/> are labelled <paramref name="labels"/>; the default is kept as nothing.</summary>
    /// <param name="id">The id of the controller's kind (<see cref="ControllerInput.IdOf"/>).</param>
    /// <param name="labels">What the player says is printed on its face buttons.</param>
    public void Label(string id, FaceLabels labels)
    {
        if (labels == FaceLabels.Default)
            LabelsByKind.Remove(id);
        else
            LabelsByKind[id] = labels.ToString();
    }

    /// <summary>
    /// The engine's bindings for the controls of its own actions, which a game or a player may replace: a game by
    /// naming other standard buttons for a control (<see cref="Load"/>), a player by choosing.
    /// </summary>
    public static Dictionary<string, List<string>> StandardBindings => new()
    {
        // The player's directions are on the arrow keys, the D-pad and the left stick (#4747).
        [GameAction.Left.Name] = ["key:Left", "pad:13", "axis:0-"],
        [GameAction.Right.Name] = ["key:Right", "pad:14", "axis:0+"],
        [GameAction.Up.Name] = ["key:Up", "pad:11", "axis:1-"],
        [GameAction.Down.Name] = ["key:Down", "pad:12", "axis:1+"],
        [GameAction.Jump.Name] = ["key:X", "face:0"],
        [GameAction.Attack.Name] = ["key:Z", "face:2"],
        [GameAction.Pause.Name] = ["key:Enter", "pad:6"],
        [GameAction.Confirm.Name] = ["key:X"],
        [GameAction.Cancel.Name] = ["key:Z"],
    };

    /// <summary>
    /// The menus' directions, each with the player's direction of the same way, whose buttons it has as well, and the
    /// buttons it always has: its arrow key and its D-pad button. They are no control, so nothing the player binds
    /// takes those from the menus, and the menus can always be moved about (#4747).
    /// </summary>
    internal static readonly Dictionary<string, (string Player, string[] Always)> MenuDirections = new()
    {
        [GameAction.MenuLeft.Name] = (GameAction.Left.Name, ["key:Left", "pad:13"]),
        [GameAction.MenuRight.Name] = (GameAction.Right.Name, ["key:Right", "pad:14"]),
        [GameAction.MenuUp.Name] = (GameAction.Up.Name, ["key:Up", "pad:11"]),
        [GameAction.MenuDown.Name] = (GameAction.Down.Name, ["key:Down", "pad:12"]),
    };

    /// <summary>
    /// The version of the file's layout. 1 from #4747, when the player's directions became controls the player binds:
    /// a file before it holds the directions' standard buttons of then, which no player chose, and they are read as
    /// unbound, to be given the standard buttons of now.
    /// </summary>
    [JsonName("Version")]
    private int? KeptVersion { get; set; }

    /// <summary>The version of the file's layout this game writes (<see cref="Version"/>).</summary>
    private const int CurrentVersion = 1;

    /// <summary>
    /// How the controllers' sticks are read as directions, as the game's settings put it while it is played (#4747);
    /// not kept in the file. A binding of a stick's axis is held as the stick reads, not by the axis alone.
    /// </summary>
    [JsonIgnore]
    public StickReading Stick { get; set; } = StickReading.Standard;

    /// <summary>Whether the options hold buttons for <paramref name="action"/>, if only none: the player's, or standard ones.</summary>
    /// <param name="action">The action's name; one of the menus' directions always has buttons.</param>
    public bool Binds(string action) => MenuDirections.ContainsKey(action) || Bindings.ContainsKey(action);

    /// <summary>
    /// The buttons bound to a control now; for one of the menus' directions, its own buttons and those of the player's
    /// direction of the same way.
    /// </summary>
    /// <param name="action">The control's name: an action's, or another a scheme keeps an input's buttons under.</param>
    /// <returns>The buttons, each as <see cref="Bindings"/> writes it; none for a control that has none.</returns>
    public IReadOnlyList<string> ButtonsOf(string action) =>
        MenuDirections.TryGetValue(action, out (string Player, string[] Always) menu)
            ? [.. menu.Always.Union(ButtonsOf(menu.Player))]
            : Bindings.GetValueOrDefault(action) ?? [];

    /// <summary>Whether the file at <paramref name="file"/> is one of the game's options, by the buttons they always hold.</summary>
    /// <param name="file">The file's path on disk; one that is not there is none.</param>
    public static bool IsOptions(string file) => File.Exists(file) && File.ReadAllText(file).Contains("\"Bindings\"", StringComparison.Ordinal);

    /// <summary>
    /// Reads the options kept in <paramref name="file"/>, or new ones when there is no such file yet. A control with no
    /// binding yet is bound to its standard buttons: those <paramref name="gameStandard"/> gives it, the game's own
    /// controls and any of the engine's the game puts elsewhere, or else the engine's (<see cref="StandardBindings"/>).
    /// A control the file binds keeps its binding.
    /// </summary>
    /// <param name="file">The file's path on disk, which <see cref="Save()"/> writes to from then on.</param>
    /// <param name="gameStandard">The game's standard buttons, by the control's name.</param>
    /// <exception cref="InvalidDataException">The file cannot be read as options.</exception>
    public static Options Load(string file, IReadOnlyDictionary<string, List<string>> gameStandard)
    {
        ArgumentNullException.ThrowIfNull(gameStandard);
        try
        {
            var options = new Options();
            if (File.Exists(file))
                options.Deserialize(File.ReadAllText(file));
            else
                options.KeptVersion = CurrentVersion;

            // A file older than the version's own has none, and is of version 0.
            if ((options.KeptVersion ?? 0) < CurrentVersion)
            {
                foreach (GameAction direction in GameAction.Directions)
                    options.Bindings.Remove(direction.Name);
                options.KeptVersion = CurrentVersion;
            }

            foreach ((string control, List<string> buttons) in gameStandard)
                options.Bindings.TryAdd(control, [.. buttons]);
            foreach ((string control, List<string> buttons) in StandardBindings)
                options.Bindings.TryAdd(control, buttons);
            options._file = file;
            return options;
        }
        catch (JsonReadException exception)
        {
            throw new InvalidDataException($"The options file {file} cannot be read: {exception.Message}", exception);
        }
    }

    /// <summary>Writes the options to the file they were loaded from.</summary>
    /// <exception cref="InvalidOperationException">They were not loaded from a file.</exception>
    public void Save()
    {
        if (_file.Length == 0)
            throw new InvalidOperationException("These options were not loaded from a file, so there is nowhere to save them.");
        Save(_file);
    }

    /// <summary>Writes the options to <paramref name="file"/>.</summary>
    /// <param name="file">The file's path on disk, whose folder is made if there is none.</param>
    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)) ?? ".");
        File.WriteAllText(file, Serialize());
    }

    /// <summary>How far an axis must be pushed, of its whole reach, to count as pressed.</summary>
    public const float AxisPressed = 0.5f;

    /// <summary>The key a press is, as a binding writes it, where it is a key going down; null for anything else.</summary>
    /// <param name="event">What the player did; a key's repeating as it is held down is no press.</param>
    public static string? KeyOf(InputEvent @event) =>
        @event is InputEventKey { Pressed: true, Echo: false } key ? KeyBinding(key.Keycode) : null;

    /// <summary>The binding of a key.</summary>
    /// <param name="key">The key by what it types, not by where it lies on the keyboard.</param>
    public static string KeyBinding(Key key) => $"key:{OS.GetKeycodeString(key)}";

    /// <summary>The binding of an axis pushed one way.</summary>
    /// <param name="axis">Godot's number for the axis.</param>
    /// <param name="positive">Whether it is pushed the way that reads more than nothing: right, down, or a trigger pulled.</param>
    public static string AxisButton(int axis, bool positive) => $"axis:{axis}{(positive ? "+" : "-")}";

    /// <summary>Whether a binding is a key's.</summary>
    /// <param name="button">The button, as <see cref="Bindings"/> writes it.</param>
    public static bool IsKey(string button) => button.StartsWith("key:", StringComparison.Ordinal);

    /// <summary>The binding of a controller's face button by where it lies, Godot's 0 at the bottom, 1 to the right, 2 to the left and 3 at the top.</summary>
    /// <param name="place">The place's number, 0 to 3.</param>
    public static string FaceButton(int place) => $"face:{place}";

    /// <summary>The binding of a controller's button that comes by the controller's own number alone (<see cref="RawButtons"/>).</summary>
    /// <param name="button">The controller's own number for the button.</param>
    public static string RawButton(int button) => $"raw:{button}";

    /// <summary>The controller's own number for the button a binding of one that comes by it alone names; none for any other binding.</summary>
    /// <param name="button">The button, as <see cref="Bindings"/> writes it.</param>
    public static int? RawButtonOf(string button) =>
        button.StartsWith("raw:", StringComparison.Ordinal)
        && int.TryParse(button["raw:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int number) && number >= 0 ? number : null;

    /// <summary>
    /// The place a binding of a face button (<see cref="FaceButton"/>) names; none for any other binding, and none for
    /// a face button bound before #4896 (<see cref="IsOldFaceButton"/>).
    /// </summary>
    /// <param name="button">The button, as <see cref="Bindings"/> writes it.</param>
    public static int? FacePlaceOf(string button) =>
        button.StartsWith("face:", StringComparison.Ordinal) && int.TryParse(button["face:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int place) ? place : null;

    /// <summary>
    /// Whether <paramref name="button"/> is a face button as the options bound it before #4896, by the number Godot
    /// gives it, "pad:0" to "pad:3": read as Godot gives that number, whatever is printed on it or where it lies; never
    /// written now, so a binding the player makes takes the face button by where it lies (<see cref="FaceButton"/>).
    /// </summary>
    /// <param name="button">The button, as <see cref="Bindings"/> holds it.</param>
    public static bool IsOldFaceButton(string button) =>
        button.StartsWith("pad:", StringComparison.Ordinal)
        && int.TryParse(button["pad:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int number) && number is >= 0 and <= 3;

    /// <summary>
    /// Puts back the buttons each of <paramref name="controls"/> has until the player chooses otherwise: the engine's
    /// own for the controls of its actions and <paramref name="gameStandard"/> for the game's.
    /// </summary>
    /// <param name="controls">The controls' names.</param>
    /// <param name="gameStandard">The game's standard buttons, by the control's name, which go before the engine's.</param>
    /// <exception cref="InvalidOperationException">A control has no standard buttons.</exception>
    public void RestoreBindings(IEnumerable<string> controls, IReadOnlyDictionary<string, List<string>> gameStandard)
    {
        ArgumentNullException.ThrowIfNull(controls);
        ArgumentNullException.ThrowIfNull(gameStandard);
        Dictionary<string, List<string>> engineStandard = StandardBindings;
        foreach (string control in controls)
        {
            List<string> standard = gameStandard.GetValueOrDefault(control) ?? engineStandard.GetValueOrDefault(control)
                ?? throw new InvalidOperationException($"The control \"{control}\" has no standard buttons to be put back.");
            Bindings[control] = [.. standard];
        }
    }
}
