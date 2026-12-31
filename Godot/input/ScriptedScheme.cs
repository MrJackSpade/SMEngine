using Engine.Configuration;
using Engine.Content;
using Godot;
using Engine.Shared;
using Engine.Values;

namespace Engine.Input;

/// <summary>
/// A control scheme of a mod's for the player's buttons: its data in <see cref="ControlScheme.Folder"/>, and its code
/// (<see cref="SchemeCode"/>), which answers each update. A game that settles what its own schemes answer lays its own
/// over this one, so that a mod's is settled as they are (<see cref="InstalledSchemes.Played"/>).
/// </summary>
public sealed class ScriptedScheme : ControlScheme
{
    /// <summary>What the name of a scheme's file of data ends with, after the scheme's own name.</summary>
    private const string Ending = ".json";

    /// <summary>The scheme's code, which each update is answered by.</summary>
    private readonly SchemeCode _code;

    /// <summary>The player's configuration, given to the code on each update.</summary>
    private readonly IConfiguration _configuration;

    /// <summary>The scheme named <paramref name="name"/>, of <paramref name="data"/> and <paramref name="code"/>, given the player's <paramref name="configuration"/>.</summary>
    /// <param name="name">The scheme's name, which is its file's without the ending.</param>
    /// <param name="data">The scheme's data (<see cref="Read"/>).</param>
    /// <param name="code">The scheme's code, as the game has it run.</param>
    /// <param name="configuration">The player's configuration.</param>
    public ScriptedScheme(string name, ControlSchemeData data, SchemeCode code, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(data);
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        Name = name;
        Inputs = InputsOf(data);
        Rules = data.Rules ?? [];
        _code = code ?? throw new ArgumentNullException(nameof(code));
    }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <inheritdoc/>
    public override IReadOnlyList<SchemeInput> Inputs { get; }

    /// <summary>The names of the rules its data says it plays by (<see cref="ControlSchemeData.Rules"/>), which are the game's to know.</summary>
    public IReadOnlyList<string> Rules { get; }

    /// <inheritdoc/>
    public override void Step(SchemeInputs inputs, SchemeSituation situation, SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(intents);
        _code.Step(Inputs, inputs, situation, _configuration, intents);
    }

    /// <summary>The scheme is left, and what its code kept with it.</summary>
    public void LetGo() => _code.LetGo();

    /// <summary>What the scheme's code says is chosen (<see cref="SchemeCode.Shown"/>); empty for nothing.</summary>
    public string Shown => _code.Shown();

    /// <summary>The inputs <paramref name="data"/> declares.</summary>
    /// <param name="data">The scheme's data; an input it gives no buttons has none until the player gives it one.</param>
    internal static IReadOnlyList<SchemeInput> InputsOf(ControlSchemeData data) => [.. data.Inputs.Select(input => new SchemeInput(input.Key, input.Value.Name, input.Value.Buttons ?? [], Kind: input.Value.Kind ?? SchemeInputKind.Button))];

    /// <summary>The names of the schemes <paramref name="content"/> has: their files', in order. The mods' intents and their rules of the controls lie beside them, and are none.</summary>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    public static IReadOnlyList<string> NamesIn(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return [.. content.FilesWithin(Folder).Where(file => file.EndsWith(Ending, StringComparison.Ordinal) && $"{Folder}/{file}" is not (DeclaredIntents.File or ControlRules.File)).Select(file => file[..^Ending.Length])];
    }

    /// <summary>The data of the scheme named <paramref name="name"/>.</summary>
    /// <exception cref="ContentException">It cannot be read, or what it says cannot be played.</exception>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="name">The scheme's name, which is its file's without the ending.</param>
    /// <param name="own">The names of the game's own schemes, which none of a mod's may take.</param>
    public static ControlSchemeData Read(ContentLibrary content, string name, IReadOnlyCollection<string> own) => ReadFile(content, $"{Folder}/{name}{Ending}", own);

    /// <summary>The data of the scheme the file at <paramref name="path"/> gives.</summary>
    /// <exception cref="ContentException">It cannot be read, or what it says cannot be played.</exception>
    /// <param name="content">The content the file is in.</param>
    /// <param name="path">The file's path within it.</param>
    /// <param name="own">The names of the game's own schemes, which none of a mod's may take.</param>
    public static ControlSchemeData ReadFile(ContentLibrary content, string path, IReadOnlyCollection<string> own)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(own);
        ControlSchemeData data = content.Data<ControlSchemeData>(path);
        if (WrongWith(data, Path.GetFileNameWithoutExtension(path), own) is { } wrong)
            throw new ContentException(path, wrong);
        return data;
    }

    /// <summary>What keeps <paramref name="data"/>, of the scheme named <paramref name="name"/>, from being played; null where nothing does.</summary>
    /// <param name="data">The scheme's data as read.</param>
    /// <param name="name">The scheme's name, by its file.</param>
    /// <param name="own">The names of the game's own schemes, which none of a mod's may take.</param>
    /// <returns>What is wrong, worded to follow the file's name.</returns>
    private static string? WrongWith(ControlSchemeData data, string name, IReadOnlyCollection<string> own)
    {
        if (data.Name.Length == 0 || data.Code.Length == 0 || data.Inputs.Count == 0)
            return "gives no name, no code or no inputs.";
        if (own.Any(scheme => name.Equals(scheme, StringComparison.OrdinalIgnoreCase)))
            return $"is named as the game's own {name.ToUpperInvariant()}.";
        if (!data.Code.StartsWith(Folder + "/", StringComparison.Ordinal))
            return $"names its code \"{data.Code}\", which is not in {Folder}/: a control scheme's code is kept there, apart from what changes play.";
        if (data.Inputs.FirstOrDefault(input => input.Value.Name.Length == 0).Key is { } nameless)
            return $"gives the input \"{nameless}\" no name.";
        string[] lacking = [.. GameAction.MenuControls.Select(action => action.Name).Where(action => !data.Inputs.ContainsKey(action))];
        if (lacking.Length > 0 && lacking.Length < GameAction.MenuControls.Count)
            return $"has inputs for the menus, and none for \"{lacking[0]}\": a scheme that moves about the menus has every one of them.";
        if (data.For == SchemeFor.Physical)
        {
            if (data.Screen is not null)
                return "is physical, and gives controls on the screen.";
            foreach (string button in data.Inputs.Values.SelectMany(input => input.Buttons ?? []))
            {
                try
                {
                    InputMapping.Read(button);
                }
                catch (InvalidDataException exception)
                {
                    return exception.Message;
                }
            }

            foreach ((string input, SchemeInputData given) in data.Inputs)
            {
                bool onStick = given.Kind == SchemeInputKind.Stick;
                if (given.Buttons?.FirstOrDefault(button => Sticks.NumberOf(button) is not null != onStick) is { } unfit)
                    return onStick ? $"has its input \"{input}\", a stick, on \"{unfit}\", which is no whole stick." : $"has its input \"{input}\", a button, on \"{unfit}\", a whole stick.";
            }

            return null;
        }

        if (data.Inputs.FirstOrDefault(input => input.Value.Buttons is not null).Key is { } bound)
            return $"is for a touch screen, and gives \"{bound}\" buttons.";
        if (data.Rules is not null)
            return "is for a touch screen, and gives rules: the scheme it is laid over plays by its own.";
        if (data.Inputs.Keys.FirstOrDefault(input => data.Screen?.ContainsKey(input) != true) is { } unplaced)
            return $"lays its input \"{unplaced}\" nowhere on the screen.";
        if (data.Screen!.Keys.FirstOrDefault(placed => !data.Inputs.ContainsKey(placed)) is { } unknown)
            return $"lays \"{unknown}\" on the screen, which is none of its inputs.";
        return data.Screen.FirstOrDefault(placed => placed.Value.Size <= 0).Key is { } nothing ? $"gives \"{nothing}\" no size on the screen." : null;
    }
}

/// <summary>A control scheme of a mod's for a touch screen, with controls of its own laid over play (<see cref="ScriptedScheme"/>).</summary>
public sealed class ScriptedTouchScheme : TouchScheme
{
    /// <summary>The scheme's code, which each update is answered by.</summary>
    private readonly SchemeCode _code;

    /// <summary>The player's configuration, given to the code on each update.</summary>
    private readonly IConfiguration _configuration;

    /// <summary>The scheme named <paramref name="name"/>, of <paramref name="data"/> and <paramref name="code"/>, given the player's <paramref name="configuration"/>.</summary>
    /// <param name="name">The scheme's name, which is its file's without the ending.</param>
    /// <param name="data">The scheme's data (<see cref="ScriptedScheme.Read"/>).</param>
    /// <param name="code">The scheme's code, as the game has it run.</param>
    /// <param name="configuration">The player's configuration.</param>
    public ScriptedTouchScheme(string name, ControlSchemeData data, SchemeCode code, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(data);
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        Name = name;
        Inputs = ScriptedScheme.InputsOf(data);
        Screen = [.. (data.Screen ?? []).Select(placed => new TouchPlace(
            placed.Key, data.Inputs[placed.Key].Name, data.Inputs[placed.Key].Kind == SchemeInputKind.Stick ? TouchShape.Stick : TouchShape.Round,
            placed.Value.Corner, new Vector2(placed.Value.At.X, placed.Value.At.Y), placed.Value.Size))];
        _code = code ?? throw new ArgumentNullException(nameof(code));
    }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <inheritdoc/>
    public override IReadOnlyList<SchemeInput> Inputs { get; }

    /// <inheritdoc/>
    public override IReadOnlyList<TouchPlace> Screen { get; }

    /// <inheritdoc/>
    public override void Step(SchemeInputs inputs, SchemeSituation situation, SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(intents);
        _code.Step(Inputs, inputs, situation, _configuration, intents);
    }

    /// <summary>The scheme is left, and what its code kept with it.</summary>
    public void LetGo() => _code.LetGo();
}
