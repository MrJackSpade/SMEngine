using Engine.Configuration;
using Engine.Core;
using Engine.Input;
using Engine.Settings;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The controls laid over play on a touch screen (#4814), while they are shown (<see cref="ShownWith"/>):
/// those of the touch scheme chosen, each where it stands (<see cref="TouchLayout"/>). It knows which finger is on
/// which, and gives the scheme what each is doing (<see cref="WithFingers"/>). They are laid out in the display's own pixels,
/// again as the display, the scheme or the player's layout of them changes; they are drawn by the game, over play and under the screens laid over it, and
/// are not the game's picture's.
/// </summary>
public partial class TouchOverlay : CanvasLayer, ITakes<InstalledSchemes>
{
    /// <summary>The control schemes there are, handed by the session it is made with.</summary>
    private InstalledSchemes? _schemes;

    /// <inheritdoc/>
    public void Take(InstalledSchemes service) => _schemes = service;

    /// <summary>The game played, which the scheme's answers are asked for in the situation of.</summary>
    private readonly GameSession _session;

    /// <summary>The lettering the controls' words are in.</summary>
    private readonly TouchLook _look;

    /// <summary>The controls as they were last laid out; none until they are first shown.</summary>
    private TouchLayout? _layout;

    /// <summary>The scheme's inputs the fingers held in the update before.</summary>
    private HashSet<string> _heldBefore = [];

    /// <summary>What its settings are read from: the configuration of the game it is laid over.</summary>
    private IConfiguration Configuration => _session.Configuration;

    /// <summary>
    /// TOUCH CONTROLS (#4814): the controls laid over play on a touch screen. The machine's; until the player sets it,
    /// they are laid over play where the game runs on Android and no controller is connected (<see cref="ShownWith"/>).
    /// </summary>
    [Configuration("Touch:TouchControls", Key = "ControlSettings:TouchControls", Order = 10)]
    private partial bool? TouchControls { get; }

    /// <summary>How solid every touch control laid over play is, from none to as it is drawn, which it starts at (#5196).</summary>
    [Configuration("Touch:TouchOpacity", Key = "ControlSettings:TouchOpacity", Default = StandardSettings.FullLevel, Max = StandardSettings.FullLevel, Step = StandardSettings.LevelStep, Order = 40)]
    private partial int TouchOpacity { get; }

    /// <summary>
    /// Whether the controls are laid over play with TOUCH CONTROLS as <paramref name="set"/>: as it is set, or, while the
    /// player has not set it, on Android with no controller connected.
    /// </summary>
    /// <param name="set">What the player has set, or none.</param>
    public static bool ShownWith(bool? set) => set ?? (OS.HasFeature("android") && Controllers.Read().Count == 0);

    /// <summary>The controls of the session's play, laid over it in the display's own pixels.</summary>
    /// <param name="session">The game they are played with, whose settings choose the scheme; nothing is laid out until <see cref="Refresh"/>.</param>
    /// <param name="look">The lettering the controls' words are in.</param>
    public TouchOverlay(GameSession session, TouchLook look)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _look = look ?? throw new ArgumentNullException(nameof(look));
        session.Hand(this);
        FollowViewportEnabled = false;
        Visible = false;
    }

    /// <summary>
    /// <paramref name="input"/> with what the touch scheme answers in this update, by the fingers on its controls; as it is
    /// while they are not shown. Called once an update of play.
    /// </summary>
    /// <param name="input">What the player's devices give in this update, the fingers on the screen among it.</param>
    public GameInput WithFingers(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Visible || _layout is not { Scheme: var scheme } layout)
            return input;
        var states = new Dictionary<string, InputState>(StringComparer.Ordinal);
        foreach (TouchControl control in layout.Controls)
        {
            foreach ((string given, InputState state) in control.Read([.. input.Touches.Select(touch => (touch.Finger, Pointer.OnItem(control, touch.At)))]))
            {
                // Two controls may be mapped to one input: it is held while either is.
                foreach (string name in scheme.InputsOf(_session, given))
                    states[name] = state with { Held = state.Held || states.GetValueOrDefault(name).Held };
            }
        }

        foreach ((string name, InputState state) in states.ToArray())
            states[name] = state with { Pressed = state.Held && !_heldBefore.Contains(name) };
        _heldBefore = [.. states.Where(state => state.Value.Held).Select(state => state.Key)];
        var intents = new SchemeIntents();
        scheme.Step(new SchemeInputs(states), _session.Definition.SituationOf(_session), intents);
        return input.With(intents);
    }

    /// <summary>
    /// Shows the controls or not, as the settings now say, and over play the player plays alone
    /// (<paramref name="playerPlays"/>, #4835), laid out again for another scheme, display, language or layout of the player's,
    /// and as solid as the player has them.
    /// </summary>
    /// <param name="session">The game, whose settings say whether they show, how solid they are and which scheme's they are.</param>
    /// <param name="playerPlays">Whether play is the player's own now; while it is not, as in a demo, they are hidden.</param>
    public void Refresh(GameSession session, bool playerPlays)
    {
        ArgumentNullException.ThrowIfNull(session);
        Visible = playerPlays && ShownWith(TouchControls);
        if (!Visible)
            return;
        if (_layout?.IsCurrent != true)
            Lay(session);

        // Every control as solid as the player has them (#5196).
        float opacity = TouchOpacity / (float)StandardSettings.FullLevel;
        foreach (TouchControl control in _layout!.Controls)
        {
            if (control.Modulate.A != opacity)
                control.Modulate = control.Modulate with { A = opacity };
        }
    }

    /// <summary>
    /// <paramref name="area"/> of the display, raised above every control it would lie under while the controls show,
    /// with a gap of <see cref="Gap"/> pixels; as it is where none is in its way, or where the player has put them so that
    /// it would leave the display.
    /// </summary>
    /// <param name="area">Where something of the HUD's would lie, as the weapon readout, in the display's pixels.</param>
    public Rect2I Clear(Rect2I area)
    {
        if (!Visible)
            return area;
        Rect2I raised = area;
        foreach (TouchControl control in (_layout?.Controls ?? []).OrderByDescending(control => control.Position.Y))
        {
            var under = new Rect2I((Vector2I)control.Position.Floor(), (Vector2I)control.Size.Ceil());
            if (under.Intersects(raised))
                raised.Position = new Vector2I(raised.Position.X, under.Position.Y - Gap - raised.Size.Y);
        }

        return raised.Position.Y < 0 ? area : raised;
    }

    /// <summary>The pixels left between a control and what <see cref="Clear"/> raises above it.</summary>
    public const int Gap = 4;

    /// <summary>Lays the controls out as they now stand, in place of those there were.</summary>
    /// <param name="session">The game, by whose settings and display they are laid; what the fingers held of the old ones is forgotten.</param>
    private void Lay(GameSession session)
    {
        foreach (TouchControl control in _layout?.Controls ?? [])
        {
            RemoveChild(control);
            control.QueueFree();
        }

        _heldBefore = [];
        _layout = new TouchLayout(session, _schemes ?? throw new InvalidOperationException("The touch controls were handed no control schemes."), (GetParent() as GameHud)?.StripHeight ?? 0, _look);
        foreach (TouchControl control in _layout.Controls)
            AddChild(control);
    }
}
