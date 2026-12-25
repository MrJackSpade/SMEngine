using Engine.Core;
using Godot;

namespace Engine.Input;

/// <summary>
/// The player's devices: which buttons they hold, each as a binding writes it, and nothing of what any is for. It is the
/// first of the layers input passes through (<see cref="ControlSchemes"/>). The keys are read from Godot, and the
/// controllers through <see cref="ControllerInput"/>, Godot's own state of them passed through but for a controller the
/// player made a layout for (#4753): an axis is down once pushed the deadzone (<see cref="Options.Stick"/>), and a stick is
/// read as one push. It remembers every press between two updates so that a quick tap is not lost, and
/// reads only the controllers that are read (<see cref="Controllers"/>), worked out again as controllers come and go.
/// The mouse is the pointer (<see cref="Pointer"/>, #4627): where it stands in the game's pixels, its left button
/// pressing, its right asking to go back and its wheel's steps; a tap on a touch screen comes as the mouse's left button,
/// as Godot gives it. The system's arrow hides as a controller's button is pressed and shows again as the mouse moves.
/// Each finger on a touch screen is read where it stands (#4814), and one that touched and let go between two updates is
/// still given once. A finger is the pointer's too (#4836, #4837, #4838, #4844): as it moves, a swipe a step the way it has
/// moved most each time it has moved a step's length; let go soon, having moved hardly at all and swiped nothing, a tap,
/// which presses where it let go. Godot's own turning of touches into the mouse's clicks is off (the project's
/// settings), as a click the moment a finger touches would take what a swipe is begun on.
/// A rumble is felt on the device the player plays on (<see cref="Feel"/>).
/// </summary>
public partial class DeviceInputSource : Node
{
    /// <summary>The buttons that went down since they were last taken, and the keys that went down and were not seen to be let go.</summary>
    private readonly HashSet<string> _pressedSinceTaken = [];

    /// <summary>Those of them that went from up to down since they were last taken: a key or a controller's button, and no way of a stick, which is noted wherever it is pushed.</summary>
    private readonly HashSet<string> _wentDown = [];

    /// <summary>The buttons given as down as they were last taken.</summary>
    private HashSet<string> _downAsTaken = [];

    /// <summary>The keys that went down and were not seen to be let go: which are still down is asked of Godot as they are taken.</summary>
    private readonly HashSet<Key> _keys = [];

    /// <summary>The buttons that went down since they were last taken, in order.</summary>
    private readonly List<string> _buttonsSinceTaken = [];

    /// <summary>The keys the window has taken from play (<see cref="WindowShortcut"/>), until they are let go.</summary>
    private readonly HashSet<Key> _takenByWindow = [];

    /// <summary>For each controller, what was down on it as it was last read: as a press is taken, and as a button is held.</summary>
    private readonly Dictionary<int, HashSet<string>> _shown = [], _held = [];

    /// <summary>The controllers as the game reads them; none until <see cref="Watch"/>.</summary>
    private ControllerInput? _controllerInput;

    /// <summary>The controllers read, by Godot's numbers for them, as they stood when they last came or went.</summary>
    private HashSet<int> _controllers = [];

    /// <summary>
    /// The controller the player plays on, by Godot's number for it: the read one whose button was last pressed; none
    /// before one is, once a key, the mouse or a finger is used after it, and once it goes.
    /// </summary>
    private int? _controllerPlayed;

    /// <summary>Sets the controller the player plays on, and tells it about (<see cref="Controllers.Played"/>).</summary>
    /// <param name="controller">Godot's number for the controller; null for none, as the player plays by the keys, the mouse or touch.</param>
    private void Play(int? controller) => _controllerPlayed = Controllers.Played = controller;

    /// <summary>How hard a handheld is shaken for a heavy rumble and for a light one, of its whole strength.</summary>
    private const float HeavyOnHandheld = 1f, LightOnHandheld = 0.35f;

    /// <summary>The pixel the pointer was last seen in, and the one it stood in as it was last taken; none before it was.</summary>
    private Vector2I? _pointerAt, _pointerTakenAt;

    /// <summary>What was asked of the pointer since it was last taken: a press, going back, and the wheel's steps.</summary>
    private bool _pointerPressed, _pointerBack;

    /// <summary>The steps the wheel was turned since the pointer was last taken: more than nothing down, less up.</summary>
    private int _wheel;

    /// <summary>The fingers down, by Godot's number for each, where they stand; and those let go since they were last taken that went down since, where they let go.</summary>
    private readonly Dictionary<int, Vector2I> _fingers = [];

    /// <summary>The fingers that both went down and let go since they were last taken, each where it let go.</summary>
    private readonly List<Touch> _tapsSinceTaken = [];

    /// <summary>The fingers that went down since they were last taken.</summary>
    private readonly HashSet<int> _downSinceTaken = [];

    /// <summary>
    /// For each finger down: where it went down, the update it went down in, by the pointer's takings, how far from there
    /// it has moved, where its next swipe's step is measured from, and whether it has swiped.
    /// </summary>
    private readonly Dictionary<int, (Vector2I From, int Taken, float Far, Vector2I Anchor, bool Swiped)> _strokes = [];

    /// <summary>How many times the pointer has been taken: once an update.</summary>
    private int _pointerTakings;

    /// <summary>Whether the press since the pointer was last taken was a tap, and the way a finger was swiped since then.</summary>
    private bool _tapped;

    /// <summary>The way a finger was swiped since the pointer was last taken; none if none was.</summary>
    private Swipe _swiped;

    /// <summary>Whether the mouse's left button is down.</summary>
    private bool _pointerDown;

    /// <summary>
    /// The most a finger moves and still taps, in the game's pixels; the most updates a tap lasts, a finger held longer
    /// being a long press; and how far a finger moves the way it moves most for each step of a swipe.
    /// </summary>
    private const int TapReach = 6, TapUpdates = 20, SwipeStep = 16;

    /// <summary>Begins reading the devices, the controllers through the layouts and the reading of the sticks in <paramref name="options"/>.</summary>
    /// <param name="options">The player's options, read again each time a controller is.</param>
    public void Watch(Options options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _controllerInput = new ControllerInput(options);
        _controllers = [.. Controllers.Read()];
    }

    /// <inheritdoc/>
    public override void _EnterTree() => Godot.Input.JoyConnectionChanged += ControllersChanged;

    /// <inheritdoc/>
    public override void _ExitTree() => Godot.Input.JoyConnectionChanged -= ControllersChanged;

    /// <summary>A controller came or went: the controllers read are worked out again.</summary>
    /// <param name="controller">Godot's number for the controller, none of whose raw buttons is down; all are looked at again.</param>
    /// <param name="connected">Whether it came, which is not read either.</param>
    private void ControllersChanged(long controller, bool connected)
    {
        RawButtons.Forget((int)controller);
        _controllers = [.. Controllers.Read()];
        if (_controllerPlayed is int played && !_controllers.Contains(played))
            Play(null);
        if (Controllers.LastPressed is int pressed && !_controllers.Contains(pressed))
            Controllers.LastPressed = null;
    }

    /// <summary>As the window loses focus with the controllers read only in it, Godot lets go of their buttons, and so are the raw ones.</summary>
    /// <param name="what">Godot's number for what it tells of.</param>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && Godot.Input.IgnoreJoypadOnUnfocusedApplication)
            RawButtons.ForgetAll();
    }

    /// <inheritdoc/>
    public override void _Input(InputEvent @event)
    {
        // Noted whatever takes the devices, so that one let go meanwhile is not held for good.
        if (@event is InputEventJoypadRawButton noted)
            RawButtons.Note(noted);

        // Godot's own chooser, up, takes the devices itself (#5228).
        if (FileChooser.GodotsIsUp)
            return;

        if (@event is InputEventJoypadRawButton raw)
        {
            if (_controllers.Contains(raw.Device) && RawButtons.IsAlone(Godot.Input.IsJoyKnown(raw.Device), raw.Mapped))
                ReadPress(raw.Device, raw.Pressed);
            return;
        }

        if (@event is InputEventJoypadButton or InputEventJoypadMotion)
        {
            // The arrow is in the way of a game played on a controller, in a window or filling the screen.
            if (@event is InputEventJoypadButton { Pressed: true })
                Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Hidden;
            if (_controllers.Contains(@event.Device))
                ReadPress(@event.Device, @event is InputEventJoypadButton { Pressed: true });

            return;
        }

        if (@event is InputEventMouse mouse)
        {
            if (mouse is InputEventMouseButton { Pressed: true })
                Play(null);
            ReadPointer(mouse);
            return;
        }

        if (@event is InputEventScreenTouch or InputEventScreenDrag)
        {
            Play(null);
            ReadFinger(@event);
            return;
        }

        if (@event is InputEventKey keyEvent)
        {
            // F11, and Enter held with Alt, are the window's where it can be switched (#4920): taken from play from
            // their press until they are let go.
            if (!keyEvent.Pressed)
            {
                _takenByWindow.Remove(keyEvent.Keycode);
            }
            else if (WindowShortcut is not null && IsWindowShortcut(keyEvent))
            {
                if (_takenByWindow.Add(keyEvent.Keycode))
                    WindowShortcut();
                return;
            }
        }

        if (@event is InputEventKey { Pressed: true })
            Play(null);

        if (Core.Options.KeyOf(@event) is not { } key)
            return;
        _buttonsSinceTaken.Add(key);
        _pressedSinceTaken.Add(key);
        _wentDown.Add(key);
        _keys.Add(((InputEventKey)@event).Keycode);
    }

    /// <summary>Reads <paramref name="controller"/> as something of it changed, the one the player plays on where a button of it went down.</summary>
    /// <param name="controller">Godot's number for the controller, one of those read.</param>
    /// <param name="pressed">Whether a button of it went down.</param>
    private void ReadPress(int controller, bool pressed)
    {
        if (pressed)
        {
            Play(controller);
            Controllers.LastPressed = controller;
        }

        Read(controller);
    }

    /// <summary>
    /// Reads <paramref name="controller"/> as something of it changed: what went down on it is taken as pressed, a
    /// button or an axis pushed half its reach as the buttons pressed, and what it holds as a button held is read.
    /// </summary>
    /// <param name="controller">Godot's number for the controller, one of those read.</param>
    private void Read(int controller)
    {
        // A face button is taken where it lies: never as bindings made before #4896 named it, which are not written now.
        HashSet<string> shown = [.. Reading().Down(controller, Core.Options.AxisPressed).Where(button => !Core.Options.IsOldFaceButton(button))];
        _buttonsSinceTaken.AddRange(shown.Except(_shown.GetValueOrDefault(controller) ?? []));
        _shown[controller] = shown;

        HashSet<string> held = Reading().HeldOn(controller);
        string[] wentDown = [.. held.Except(_held.GetValueOrDefault(controller) ?? [])];
        _pressedSinceTaken.UnionWith(wentDown);
        _wentDown.UnionWith(wentDown);
        _held[controller] = held;
        _pressedSinceTaken.UnionWith(Reading().SticksOf(controller));
    }

    /// <summary>Has the player feel <paramref name="rumble"/>, in place of whatever rumble is felt.</summary>
    /// <param name="rumble">How hard it is and how many updates it lasts.</param>
    /// <remarks>
    /// The controller played on rumbles, a heavy rumble on its strong motor and a light one on its weak motor; played on
    /// the keys, nothing is felt. On a phone or a handheld, played by touch or by the device's own buttons, the device
    /// itself is shaken (#5245): the engine's info for a controller there says whether it is one of its own
    /// ("external") or the device's built-in controls, which shake the device. A controller of its own with no motor
    /// shakes nothing.
    /// </remarks>
    public void Feel(Rumble rumble)
    {
        ArgumentNullException.ThrowIfNull(rumble);
        double seconds = rumble.Updates / (double)Godot.Engine.PhysicsTicksPerSecond;
        bool heavy = rumble.Strength == RumbleStrength.Heavy;
        if (OS.HasFeature("mobile") && !(_controllerPlayed is int played && Godot.Input.GetJoyInfo(played)["external"].AsBool()))
        {
            Godot.Input.VibrateHandheld((int)Math.Round(seconds * 1000), heavy ? HeavyOnHandheld : LightOnHandheld);
            return;
        }

        if (_controllerPlayed is int controller)
            Godot.Input.StartJoyVibration(controller, heavy ? 0 : 1, heavy ? 1 : 0, (float)seconds);
    }

    /// <summary>
    /// F11 or Alt+Enter was pressed, which switch between filling the screen and a window: heard by whoever sets the
    /// window (<see cref="Core.GameLoop"/>). With none listening the keys are play's as any other.
    /// </summary>
    public event Action? WindowShortcut;

    /// <summary>Whether <paramref name="key"/> is pressed as F11, or as Enter with Alt held.</summary>
    /// <param name="key">The key's event, of its going down.</param>
    private static bool IsWindowShortcut(InputEventKey key) =>
        key.Keycode == Key.F11 || key.AltPressed && key.Keycode is Key.Enter or Key.KpEnter;

    /// <summary>
    /// The buttons that were down as they were taken the time before last, and were let go and went down again before they
    /// were last taken (<see cref="TakeButtonsDown"/>), as in a frame that ran long (#5740).
    /// </summary>
    public IReadOnlySet<string> PressedAgain { get; private set; } = new HashSet<string>();

    /// <summary>The buttons down both times they were last taken (<see cref="TakeButtonsDown"/>) that did not go down again between.</summary>
    public IReadOnlySet<string> HeldOn { get; private set; } = new HashSet<string>();

    /// <summary>
    /// The buttons down right now, each as a binding writes it, together with every one that went down since the last call even
    /// if it has come up again. A key the window has taken is not down until it is pressed again (<see cref="WindowShortcut"/>).
    /// </summary>
    public IReadOnlySet<string> TakeButtonsDown()
    {
        // Nothing is down for the game while Godot's own chooser is up (#5228).
        if (FileChooser.GodotsIsUp)
        {
            _pressedSinceTaken.Clear();
            return Taken([]);
        }

        var down = new HashSet<string>(_pressedSinceTaken);
        _keys.RemoveWhere(key => !Godot.Input.IsKeyPressed(key));
        down.UnionWith(_keys.Where(key => !_takenByWindow.Contains(key)).Select(Core.Options.KeyBinding));
        foreach (int controller in _controllers)
        {
            down.UnionWith(Reading().HeldOn(controller));
            down.UnionWith(Reading().SticksOf(controller));
        }

        _pressedSinceTaken.Clear();
        return Taken(down);
    }

    /// <summary>Notes <paramref name="down"/> as the buttons taken, and which of them were pressed again and which held on since the time before.</summary>
    /// <param name="down">The buttons down, with those that went down and have come up again.</param>
    /// <returns>The same buttons.</returns>
    private HashSet<string> Taken(HashSet<string> down)
    {
        HashSet<string> both = [.. down.Intersect(_downAsTaken)];
        PressedAgain = both.Intersect(_wentDown).ToHashSet();
        HeldOn = both.Except(_wentDown).ToHashSet();
        _wentDown.Clear();
        _downAsTaken = down;
        return down;
    }

    /// <summary>
    /// How far each stick is pushed now: on the controller played on, or, where that one's is let go, on the first other
    /// read whose is not. Both are let go while Godot's own chooser is up.
    /// </summary>
    public Sticks TakeSticks()
    {
        if (FileChooser.GodotsIsUp)
            return Sticks.None;
        Sticks pushed = Sticks.None;
        foreach (int controller in _controllers.OrderBy(controller => controller == _controllerPlayed ? 0 : 1))
        {
            Sticks given = Reading().PushOf(controller);
            pushed = new Sticks(pushed.Left == default ? given.Left : pushed.Left, pushed.Right == default ? given.Right : pushed.Right);
        }

        return pushed;
    }

    /// <summary>The pointer as it stands now, with what was asked of it since the last call.</summary>
    public Pointer TakePointer()
    {
        StepSwipes();
        var pointer = new Pointer(_pointerAt, _pointerAt != _pointerTakenAt, _pointerPressed, _pointerBack, _wheel, _tapped, _swiped, _pointerDown);
        _pointerTakenAt = _pointerAt;
        (_pointerPressed, _pointerBack, _wheel, _tapped, _swiped) = (false, false, 0, false, Swipe.None);
        _pointerTakings++;
        return pointer;
    }

    /// <summary>
    /// A finger down that has moved a swipe's step from where its last step was measured, the way it has moved most, swipes
    /// that way, once an update; it is measured from a step further on, so that a finger moved far swipes again on the
    /// updates after.
    /// </summary>
    private void StepSwipes()
    {
        foreach ((int finger, (Vector2I from, int taken, float far, Vector2I anchor, bool _)) in _strokes)
        {
            Vector2I moved = _fingers[finger] - anchor;
            if (Math.Max(Math.Abs(moved.X), Math.Abs(moved.Y)) < SwipeStep)
                continue;
            Vector2I step = Math.Abs(moved.X) >= Math.Abs(moved.Y) ? new Vector2I(Math.Sign(moved.X), 0) : new Vector2I(0, Math.Sign(moved.Y));
            _swiped = step == Vector2I.Left ? Swipe.Left : step == Vector2I.Right ? Swipe.Right : step == Vector2I.Up ? Swipe.Up : Swipe.Down;
            _strokes[finger] = (from, taken, far, anchor + step * SwipeStep, true);
            return;
        }
    }

    /// <summary>Each finger on a touch screen now, with each that went down since the last call and has come up again, where it came up.</summary>
    public IReadOnlyList<Touch> TakeTouches()
    {
        List<Touch> touches = [.. _fingers.Select(finger => new Touch(finger.Key, finger.Value)), .. _tapsSinceTaken];
        _tapsSinceTaken.Clear();
        _downSinceTaken.Clear();
        return touches;
    }

    /// <summary>
    /// Reads a finger on a touch screen: where it stands, in the pixel of the game it is in, as the window gives it; as it
    /// lets go it is gone, but one that went down since the fingers were last taken is kept for them once.
    /// </summary>
    /// <param name="finger">The finger's going down, moving or letting go; any other event is an error.</param>
    private void ReadFinger(InputEvent finger)
    {
        (int index, Vector2 position, bool down) = finger switch
        {
            InputEventScreenTouch touch => (touch.Index, touch.Position, touch.Pressed),
            InputEventScreenDrag drag => (drag.Index, drag.Position, true),
            _ => throw new ArgumentException($"{finger.GetType().Name} is no finger's event.", nameof(finger)),
        };
        var at = new Vector2I(Mathf.FloorToInt(position.X), Mathf.FloorToInt(position.Y));
        if (down)
        {
            if (!_fingers.ContainsKey(index))
            {
                _downSinceTaken.Add(index);
                _strokes[index] = (at, _pointerTakings, 0, at, false);
            }

            _fingers[index] = at;
            (Vector2I from, int taken, float far, Vector2I anchor, bool swiped) = _strokes[index];
            _strokes[index] = (from, taken, Math.Max(far, ((Vector2)(at - from)).Length()), anchor, swiped);
            return;
        }

        _fingers.Remove(index);
        if (_downSinceTaken.Remove(index))
            _tapsSinceTaken.Add(new Touch(index, at));

        // Let go soon, having moved hardly at all and swiped nothing, the finger tapped where it let go.
        if (_strokes.Remove(index, out (Vector2I From, int Taken, float Far, Vector2I Anchor, bool Swiped) stroke)
            && !stroke.Swiped && Math.Max(stroke.Far, ((Vector2)(at - stroke.From)).Length()) <= TapReach && _pointerTakings - stroke.Taken <= TapUpdates)
            (_pointerAt, _pointerPressed, _tapped) = (at, true, true);
    }

    /// <summary>
    /// Reads the mouse: where it stands, in the pixel of the game it is in, as every mouse event gives it in the window's
    /// own coordinates, which are the game's pixels across the whole display; its left button pressed and held, its right, and
    /// each step of its wheel. Moving it shows the arrow again.
    /// </summary>
    /// <param name="mouse">The mouse's event, of its moving or of a button of it.</param>
    private void ReadPointer(InputEventMouse mouse)
    {
        _pointerAt = new Vector2I(Mathf.FloorToInt(mouse.Position.X), Mathf.FloorToInt(mouse.Position.Y));
        if (mouse is InputEventMouseMotion)
        {
            Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Visible;
            // Let go where the window was not told of it, it is up as the mouse next moves.
            _pointerDown &= mouse.ButtonMask.HasFlag(MouseButtonMask.Left);
            return;
        }

        if (mouse is InputEventMouseButton { ButtonIndex: MouseButton.Left } left)
            _pointerDown = left.Pressed;
        if (mouse is not InputEventMouseButton { Pressed: true } button)
            return;
        switch (button.ButtonIndex)
        {
            case MouseButton.Left:
                _pointerPressed = true;
                break;
            case MouseButton.Right:
                _pointerBack = true;
                break;
            case MouseButton.WheelUp:
                _wheel--;
                break;
            case MouseButton.WheelDown:
                _wheel++;
                break;
        }
    }

    /// <summary>The buttons that went down since the last call, in the order they went down, each as a binding writes it.</summary>
    public IReadOnlyList<string> TakeButtonsPressed()
    {
        List<string> taken = [.. _buttonsSinceTaken];
        _buttonsSinceTaken.Clear();
        return taken;
    }

    /// <summary>The controllers as the game reads them; an error before <see cref="Watch"/>.</summary>
    private ControllerInput Reading() => _controllerInput ?? throw new InvalidOperationException("The devices are read before they are told what to watch.");
}
