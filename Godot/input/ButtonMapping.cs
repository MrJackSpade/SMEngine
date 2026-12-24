using Engine.Core;
using Engine.Shared;

namespace Engine.Input;

/// <summary>
/// How buttons are put on a control scheme's inputs (#4294, #5088), for a page that binds them. With the mark on an
/// input's row the next button pressed becomes that row's, and another of the scheme's inputs that has it gives it up
/// (<see cref="InputMapping.Bind"/>). Start keeps its button; so do the menus' directions, for a page that keeps them.
/// Putting the standard buttons back puts every input back as a new player has it. A game one of whose schemes is bound
/// another way says how (<see cref="Bind"/>, <see cref="Reset"/>).
/// </summary>
/// <remarks>
/// A button is named in the game's words: the words named <see cref="NoneWords"/> for an input with none,
/// <see cref="PadWords"/>, <see cref="RawWords"/> and <see cref="AxisWords"/> about a button's or an axis's <c>{number}</c>,
/// <see cref="LeftStickWords"/> and <see cref="RightStickWords"/> for a whole stick, and for a face
/// button printed with a shape, those named <c>mapping_</c> and the shape's name.
/// </remarks>
public class ButtonMapping
{
    /// <summary>The names of the words for no button, for a controller's button by its number, for one by the controller's own number alone (<see cref="RawButtons"/>), and for an axis by its number and way.</summary>
    public const string NoneWords = "mapping_none", PadWords = "mapping_pad", RawWords = "mapping_raw", AxisWords = "mapping_axis";

    /// <summary>The names of the words for the whole left stick and the whole right one.</summary>
    public const string LeftStickWords = "mapping_left_stick", RightStickWords = "mapping_right_stick";

    /// <summary>Asked for the scheme whose inputs are bound, as it is now: the player may change it while the menu that binds them is shown.</summary>
    private readonly Func<ControlScheme> _scheme;

    /// <summary>Whether the menus' directions keep their buttons.</summary>
    private readonly bool _keepsMenuDirections;

    /// <summary>The axes that read as pushed as the page of buttons was come to, each as a binding writes it: they rest there, and are no press.</summary>
    private readonly HashSet<string> _restingAxes = [];

    /// <summary>
    /// The mapping of <paramref name="session"/>'s options for the inputs of <paramref name="scheme"/>; one that gives no row a
    /// button of the menus' directions where <paramref name="keepsMenuDirections"/>, as a page whose rows take a press at
    /// once and is moved about by them.
    /// </summary>
    /// <param name="session">The game, whose options the bindings are written to.</param>
    /// <param name="scheme">Asked for the scheme bound each time it is needed, as the player may change it meanwhile.</param>
    /// <param name="keepsMenuDirections">True where the menus' directions keep their buttons; false where only Start's button is refused.</param>
    public ButtonMapping(GameSession session, Func<ControlScheme> scheme, bool keepsMenuDirections)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scheme);
        Session = session;
        _scheme = scheme;
        _keepsMenuDirections = keepsMenuDirections;
    }

    /// <summary>Whether a button has been bound, or the standard ones put back, which the options keep.</summary>
    public bool Changed { get; protected set; }

    /// <summary>The game, whose options keep the bindings and whose text names the buttons.</summary>
    protected GameSession Session { get; }

    /// <summary>The scheme whose inputs are bound, as it is now.</summary>
    protected ControlScheme Scheme => _scheme();

    /// <summary>Whether the last key or button pressed was a controller's.</summary>
    protected bool OnController { get; private set; }

    /// <summary>A page of buttons' rows: the inputs of the scheme, each with the words the player knows it by.</summary>
    public IReadOnlyList<(string Words, string Input)> Rows =>
        [.. Scheme.Inputs.Select(input => (Session.Text.Find(input.Words) ?? input.Words, input.Name))];

    /// <summary>Takes note of which device the player is on: whichever they last pressed a key or a button of.</summary>
    /// <param name="input">The update's input, whose presses are looked at; an axis pushed says nothing of the device.</param>
    public void NoteDevice(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.ButtonsPressed.LastOrDefault(button => !button.StartsWith("axis:", StringComparison.Ordinal)) is { } last)
            OnController = !last.StartsWith("key:", StringComparison.Ordinal);
    }

    /// <summary>Takes note, as a page of buttons is come to, of the axes that rest past their mark there.</summary>
    public void BeginTaking()
    {
        _restingAxes.Clear();
        var read = new ControllerInput(Session.Options);
        foreach (int controller in Controllers.Read())
        {
            for (int axis = 0; axis < ControllerInput.Axes; axis++)
            {
                float pushed = read.GetJoyAxis(controller, axis);
                if (Math.Abs(pushed) >= Options.AxisPressed)
                    _restingAxes.Add(Options.AxisButton(axis, pushed > 0));
            }
        }
    }

    /// <summary>
    /// The button pressed this update, as it comes from the device: a key, a controller's button, or a controller's
    /// axis pushed, which is how a trigger and some pads' shoulder buttons reach the game; the last of the update's, as
    /// each takes the place of the one before; an axis that rests pushed is no press. None if there is none.
    /// </summary>
    /// <param name="input">The update's input, of which the buttons newly pressed are read as the devices give them.</param>
    public string? Pressed(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.ButtonsPressed.LastOrDefault(button => !_restingAxes.Contains(button));
    }

    /// <summary>The button of the input <paramref name="input"/>, as a row names it: of the device the player is on where it has one of each.</summary>
    /// <param name="input">An input of the scheme bound, by its name, as <see cref="Rows"/> gives it.</param>
    public string ButtonOf(string input) => NameOf(Session.Options, Session.Text, Session.Schemes.Mapping.ButtonsOf(Scheme, input), OnController);

    /// <summary>
    /// The one of <paramref name="buttons"/> a page of buttons names: a controller's where <paramref name="onController"/> and
    /// there is one, a key's where not and there is one, else whichever there is; NONE where there is none. Words are in
    /// <paramref name="text"/>.
    /// </summary>
    /// <param name="options">The player's options, which say what is printed on the controller held.</param>
    /// <param name="text">The game's text, in the player's language.</param>
    /// <param name="buttons">The buttons bound to one input, as bindings write them, such as "key:z" or "pad:9".</param>
    /// <param name="onController">Whether the player is on a controller, and not the keyboard.</param>
    public static string NameOf(Options options, GameText text, IReadOnlyList<string> buttons, bool onController)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(buttons);
        if (buttons.Count == 0)
            return text.Get(NoneWords);
        FaceLabels labels = Controllers.Held is int controller ? ControllerInput.LabelsOf(options, controller) : FaceLabels.Xbox;
        return Named(text, buttons.FirstOrDefault(button => button.StartsWith("key:", StringComparison.Ordinal) != onController) ?? buttons[0], labels);
    }

    /// <summary>
    /// Makes <paramref name="pressed"/> the button of the input <paramref name="input"/>'s row, and says whether the row took
    /// it: a button of Start it does not, nor one of the menus' directions where they keep theirs. An input on a stick takes the
    /// whole of the one pushed, whatever its ways are on, and nothing else.
    /// </summary>
    /// <param name="input">The input whose row is marked, by its name.</param>
    /// <param name="pressed">The button, as a binding writes it (<see cref="Pressed"/>).</param>
    public virtual bool Bind(string input, string pressed)
    {
        ArgumentException.ThrowIfNullOrEmpty(pressed);
        if (Scheme.Inputs.FirstOrDefault(each => each.Name == input)?.Kind == SchemeInputKind.Stick)
        {
            if (StickReading.StickOf(pressed) is not { } stick)
                return false;
            pressed = Sticks.Binding(stick);
        }
        else if (Keeps(pressed))
            return false;
        Changed = true;
        Session.Schemes.Mapping.Bind(Scheme, input, pressed);
        return true;
    }

    /// <summary>Puts every input of the scheme back on its standard buttons, as a new player has it.</summary>
    public virtual void Reset()
    {
        Changed = true;
        Session.Schemes.Mapping.Restore(Scheme);
    }

    /// <summary>
    /// Whether <paramref name="pressed"/> is a button no row can be given: Start's, and where they keep theirs, one of those
    /// that move about the menus.
    /// </summary>
    /// <param name="pressed">The button, as a binding writes it.</param>
    protected bool Keeps(string pressed)
    {
        IEnumerable<GameAction> kept = _keepsMenuDirections
            ? [GameAction.Pause, GameAction.MenuUp, GameAction.MenuDown, GameAction.MenuLeft, GameAction.MenuRight]
            : [GameAction.Pause];
        return kept.SelectMany(action => Session.Options.ButtonsOf(action.Name)).Contains(pressed);
    }

    /// <summary>
    /// A button as a row names it: a key by its name; a controller's face button by what is printed on it, as a controller
    /// labelled <paramref name="labels"/> prints it (<see cref="FaceButtons.GlyphOf"/>), Xbox's coloured letters by their letters; any other as PAD and its number,
    /// or as RAW and the controller's own number for one that comes by it alone (<see cref="RawButtons"/>);
    /// an axis as AXIS, its number and its way. A face button bound before #4896 (<see cref="Options.IsOldFaceButton"/>)
    /// is named nothing: the row is blank until the player binds it again, though the button still gives the control.
    /// </summary>
    /// <param name="text">The game's text, which has the words about a number and the names of the printed shapes.</param>
    /// <param name="button">The button as a binding writes it, its kind before a colon; one of no known kind is an error.</param>
    /// <param name="labels">What is printed on the face buttons of the controller held.</param>
    private static string Named(GameText text, string button, FaceLabels labels)
    {
        string[] parts = button.Split(':', 2);
        return parts[0] switch
        {
            "key" => parts[1].ToUpperInvariant(),
            "face" when Options.FacePlaceOf(button) is int place
                && FaceButtons.GlyphOf(labels == FaceLabels.XboxColoured ? FaceLabels.Xbox : labels, place) is { } face => face.Length == 1 ? face.ToUpperInvariant() : text.Get($"mapping_{face}"),
            "pad" when Options.IsOldFaceButton(button) => "",
            "pad" => text.Get(PadWords, ("number", parts[1])),
            "raw" => text.Get(RawWords, ("number", parts[1])),
            "axis" => text.Get(AxisWords, ("number", parts[1])),
            "stick" => text.Get(Sticks.NumberOf(button) == 0 ? LeftStickWords : RightStickWords),
            "printed" => Named(text, FaceButtons.MenuButton(button == InputMapping.PrintedConfirm ? GameAction.Confirm : GameAction.Cancel, labels)!, labels),
            _ => throw new InvalidDataException($"The binding \"{button}\" is not a key's, a controller button's or an axis's."),
        };
    }
}
