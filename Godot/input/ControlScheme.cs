namespace Engine.Input;

/// <summary>What one input of a control scheme is doing in an update: whether it is held, whether it was newly pressed, and, for a stick, how far it is pulled each way as a share of its reach, from -1 to 1, right and down being more.</summary>
/// <param name="Held">Whether it is held.</param>
/// <param name="Pressed">Whether it went down since the update before, even if it has been let go again.</param>
/// <param name="X">How far a stick is pulled across, from -1, all the way left, to 1; 0 for what is no stick.</param>
/// <param name="Y">How far a stick is pulled down, from -1, all the way up, to 1; 0 for what is no stick.</param>
public readonly record struct InputState(bool Held, bool Pressed, float X = 0, float Y = 0);

/// <summary>
/// One input of a control scheme: what the player puts buttons on, or a control on the screen gives. The scheme says which
/// it has, and is told of no others.
/// </summary>
/// <param name="Name">Its name, which the player's buttons for it are kept by, and a recording writes.</param>
/// <param name="Words">What the player knows it by: the name of some of the game's words, or the words themselves.</param>
/// <param name="Buttons">The buttons it has until the player chooses others, each as a binding writes it (<see cref="Core.Options.Bindings"/>).</param>
/// <param name="Fixed">
/// Whether it is always on <paramref name="Buttons"/>, which no player's binding changes: a button a controller has one of,
/// as the menus' L, R and SELECT are the controller's own (#5227). A controller that reports it wrongly is set right by its
/// layout (<see cref="ControllerInput"/>).
/// </param>
/// <param name="Kind">What it is put on: a button, or a whole stick, by which it is told how far it is pushed (<see cref="Sticks.Binding"/>).</param>
public sealed record SchemeInput(string Name, string Words, IReadOnlyList<string> Buttons, bool Fixed = false, Engine.Shared.SchemeInputKind Kind = Engine.Shared.SchemeInputKind.Button);

/// <summary>What each input of a control scheme is doing in an update, by name: one nothing was read for does nothing.</summary>
/// <param name="states">What each input read is doing, by its name.</param>
public sealed class SchemeInputs(IReadOnlyDictionary<string, InputState> states)
{
    /// <summary>What the input named <paramref name="name"/> is doing.</summary>
    /// <param name="name">The input's name, as the scheme names it (<see cref="SchemeInput.Name"/>).</param>
    public InputState this[string name] => states.GetValueOrDefault(name);
}

/// <summary>
/// The intents a control scheme answers in an update: those held and those newly pressed. One answered and not held says no
/// more than one not answered.
/// </summary>
public sealed class SchemeIntents
{
    /// <summary>The intents held and those newly pressed, as they have been given so far.</summary>
    private readonly HashSet<GameAction> _held = [], _pressed = [];

    /// <summary>The intents held.</summary>
    public IReadOnlySet<GameAction> Held => _held;

    /// <summary>The intents newly pressed.</summary>
    public IReadOnlySet<GameAction> Pressed => _pressed;

    /// <summary>How far each intent given by a push is pushed.</summary>
    private readonly Dictionary<GameAction, Push> _pushes = [];

    /// <summary>How far each intent is pushed that an input pushed some way answers (<see cref="GameInput.PushOf"/>).</summary>
    public IReadOnlyDictionary<GameAction, Push> Pushes => _pushes;

    /// <summary>
    /// Answers <paramref name="intent"/> as <paramref name="state"/> has it. Answered more than once, it is held where any answer
    /// holds it, and pushed as the first that is pushed.
    /// </summary>
    /// <param name="intent">What the player means to do.</param>
    /// <param name="state">Whether it is held and whether it is newly pressed, and how far it is pushed, which only one held is.</param>
    public void Give(GameAction intent, InputState state)
    {
        if (state.Held)
        {
            _held.Add(intent);
            if (Push.Of(state) is var push && push != Push.None)
                _pushes.TryAdd(intent, push);
        }

        if (state.Pressed)
            _pressed.Add(intent);
    }
}

/// <summary>
/// A way to play with the controls (#5088): it says which inputs it has, and each update turns what they are doing into
/// intents (<see cref="GameAction"/>), which is all that the rest of the game reads. It may keep state of its own from one
/// update to the next, and knows nothing of the game: not what the player has, nor where they stand. The game's own and a
/// mod's are the same to whatever reads them.
/// </summary>
public abstract class ControlScheme
{
    /// <summary>The folder of the assets tree mods' schemes are in, their data and their code: what is there changes how the game is asked, and nothing of play.</summary>
    public const string Folder = "controls";

    /// <summary>The scheme's name, which the settings choose it by and the player's buttons for it are kept under.</summary>
    public abstract string Name { get; }

    /// <summary>Its inputs, in the order the player is shown them.</summary>
    public abstract IReadOnlyList<SchemeInput> Inputs { get; }

    /// <summary>
    /// Whether its inputs are on the controls of the game's own controller, which the options have always kept
    /// (<see cref="Core.Options.Bindings"/>), and not on buttons kept for this scheme alone.
    /// </summary>
    public virtual bool IsOnGameControls => false;

    /// <summary>
    /// The name the buttons of its input <paramref name="input"/> are kept under among those the options have always kept
    /// (<see cref="Core.Options.Bindings"/>), for a scheme that is on them (<see cref="IsOnGameControls"/>): the input's
    /// own, unless the scheme keeps its inputs' buttons under other names.
    /// </summary>
    /// <param name="input">The input's name.</param>
    public virtual string SharedNameOf(string input) => input;

    /// <summary>Whether it has an input named <paramref name="name"/>.</summary>
    /// <param name="name">The input's name.</param>
    public bool Has(string name) => Inputs.Any(input => input.Name == name);

    /// <summary>
    /// One update: answers in <paramref name="intents"/> what the player wants, by what <paramref name="inputs"/> are doing
    /// and the player's <paramref name="situation"/> as the update's input is read. Called once an update while the scheme
    /// is in use.
    /// </summary>
    /// <param name="inputs">What each of the scheme's inputs is doing.</param>
    /// <param name="situation">How the player stands; <see cref="SchemeSituation.None"/> with no player.</param>
    /// <param name="intents">What the scheme answers into (<see cref="SchemeIntents.Give"/>).</param>
    public abstract void Step(SchemeInputs inputs, SchemeSituation situation, SchemeIntents intents);

    /// <summary>
    /// The commands of an update of play (#5254): what the player intends by <paramref name="intents"/>, the scheme's
    /// answer with any other laid over it, in the player's <paramref name="situation"/> as their update begins and with
    /// the player's configuration, settled into what the player is to do. Asked once each played update, of the scheme
    /// play is in. A scheme each of whose intents is a command gives them as they are.
    /// </summary>
    /// <param name="intents">The update's intents.</param>
    /// <param name="situation">How the player stands as their update begins.</param>
    /// <returns>The commands; <paramref name="intents"/> itself unless the scheme says otherwise.</returns>
    public virtual GameInput Settle(GameInput intents, SchemeSituation situation) => intents;
}

/// <summary>A scheme each of whose inputs is the intent of its own name, as the menus' controls are.</summary>
/// <param name="name">The scheme's name.</param>
/// <param name="inputs">Its inputs, each named for the intent it is, in the order the player is shown them.</param>
public sealed class DirectScheme(string name, IReadOnlyList<SchemeInput> inputs) : ControlScheme
{
    /// <inheritdoc/>
    public override string Name => name;

    /// <inheritdoc/>
    public override IReadOnlyList<SchemeInput> Inputs => inputs;

    /// <inheritdoc/>
    public override bool IsOnGameControls => true;

    /// <inheritdoc/>
    public override void Step(SchemeInputs inputs, SchemeSituation situation, SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(intents);
        foreach (SchemeInput input in Inputs)
            intents.Give(new GameAction(input.Name), inputs[input.Name]);
    }
}
