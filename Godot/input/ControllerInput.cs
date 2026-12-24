using Engine.Core;
using Godot;

namespace Engine.Input;

/// <summary>What a controller's buttons and axes are now, by Godot's numbers.</summary>
public interface IPadState
{
    /// <summary>Whether button <paramref name="button"/> is pressed.</summary>
    /// <param name="button">Godot's number for the button.</param>
    bool IsPressed(int button);

    /// <summary>Whether a button is pressed that comes by the controller's own number alone (<see cref="RawButtons"/>).</summary>
    /// <param name="button">The controller's own number for the button.</param>
    bool IsRawPressed(int button);

    /// <summary>Where axis <paramref name="axis"/> is.</summary>
    /// <param name="axis">Godot's number for the axis.</param>
    /// <returns>From -1 to 1, 0 at rest; right and down are more than nothing.</returns>
    float Axis(int axis);
}

/// <summary>
/// The controllers as the game reads them (#4753): Godot's own state of each controller's buttons and axes passed
/// through, but changed where the player made a layout for the controller's kind (<see cref="Options.Layouts"/>), so
/// that what the bindings, the sticks and the menus read is what the player meant each control to be
/// (<see cref="LaidOutPad"/>). Everything of the game that reads a controller reads it here, never from Godot. It is the
/// second of the layers input passes through (<see cref="ControlSchemes"/>): what comes out of it is named buttons, whatever
/// the controller.
/// </summary>
/// <param name="options">The player's options: the layouts, the labels and how the sticks are read.</param>
public sealed class ControllerInput(Options options)
{
    /// <summary>How many buttons and axes Godot reads of a controller.</summary>
    public const int Buttons = (int)JoyButton.Max, Axes = (int)JoyAxis.Max;

    /// <summary>The id of <paramref name="device"/>'s kind, which a layout is kept by.</summary>
    /// <param name="device">Godot's number for the controller.</param>
    public static string IdOf(int device) => Godot.Input.GetJoyGuid(device);

    /// <summary>
    /// The family <paramref name="device"/>'s face buttons are read as on this platform: what the player chose for its
    /// kind in <paramref name="options"/>, or what its name and the platform suggest (<see cref="FaceButtons.Resolve"/>).
    /// </summary>
    /// <param name="options">The player's options.</param>
    /// <param name="device">Godot's number for the controller.</param>
    /// <returns>A family, never <see cref="FaceLabels.Default"/>.</returns>
    public static FaceLabels LabelsOf(Options options, int device)
    {
        ArgumentNullException.ThrowIfNull(options);
        return FaceButtons.Resolve(options.ChosenLabels(IdOf(device)), FaceButtons.ReadByLetter, Godot.Input.GetJoyName(device));
    }

    /// <summary>Where <paramref name="device"/>'s axis <paramref name="axis"/> is: Godot's answer, through the device's layout where it has one.</summary>
    /// <param name="device">Godot's number for the controller.</param>
    /// <param name="axis">Godot's number for the axis.</param>
    public float GetJoyAxis(int device, int axis) => Pad(device).Axis(axis);

    /// <summary>
    /// What is down on <paramref name="device"/>, as bindings write it: each button pressed (<see cref="ButtonsOn"/>), a face button both by where
    /// it lies (<see cref="Options.FaceButton"/>) and by the number it is given as bindings made before #4896 read it
    /// (<see cref="Options.IsOldFaceButton"/>), and each axis pushed at least <paramref name="least"/> one way.
    /// </summary>
    /// <param name="device">Godot's number for the controller.</param>
    /// <param name="least">How far an axis must be pushed to count, as a share of its reach; an axis at rest never does.</param>
    public IEnumerable<string> Down(int device, float least)
    {
        IPadState pad = Pad(device);
        foreach (string button in ButtonsOn(pad))
            yield return button;

        IPadState placed = Placed(device, pad);
        for (int place = 0; place < FaceButtons.Count; place++)
        {
            if (placed.IsPressed(place))
                yield return Options.FaceButton(place);
        }

        for (int axis = 0; axis < Axes; axis++)
        {
            float pushed = pad.Axis(axis);
            if (pushed != 0 && Math.Abs(pushed) >= least)
                yield return Options.AxisButton(axis, pushed > 0);
        }
    }

    /// <summary>The buttons pressed on <paramref name="pad"/>, as bindings write them: those by Godot's numbers, then those by the controller's own alone.</summary>
    /// <param name="pad">The controller, as Godot gives it or read through a layout.</param>
    public static IEnumerable<string> ButtonsOn(IPadState pad)
    {
        ArgumentNullException.ThrowIfNull(pad);
        return Enumerable.Range(0, Buttons).Where(pad.IsPressed).Select(button => $"pad:{button}")
            .Concat(Enumerable.Range(0, Buttons).Where(pad.IsRawPressed).Select(Options.RawButton));
    }

    /// <summary>
    /// What <paramref name="device"/> holds, as bindings write it: its buttons, its axes pushed the deadzone, and the button it
    /// prints as the one the menus confirm on and the one they go back on (<see cref="InputMapping.PrintedConfirm"/>); but not
    /// its sticks, which are read as one push each (<see cref="SticksOf"/>).
    /// </summary>
    /// <param name="device">Godot's number for the controller.</param>
    public HashSet<string> HeldOn(int device)
    {
        HashSet<string> held = [.. Down(device, options.Stick.Deadzone).Where(button => !IsStickBinding(button))];
        FaceLabels labels = LabelsOf(options, device);
        if (held.Contains(FaceButtons.MenuButton(GameAction.Confirm, labels)!))
            held.Add(InputMapping.PrintedConfirm);
        if (held.Contains(FaceButtons.MenuButton(GameAction.Cancel, labels)!))
            held.Add(InputMapping.PrintedCancel);
        return held;
    }

    /// <summary>The ways the sticks of <paramref name="device"/> are pushed, each as an axis's binding, and each stick pushed at all, as the whole stick's (<see cref="Sticks.Binding"/>).</summary>
    /// <param name="device">Godot's number for the controller.</param>
    public IEnumerable<string> SticksOf(int device)
    {
        Sticks pushed = PushOf(device);
        return StickReading.Sticks.SelectMany(stick => options.Stick.Ways(stick.Across, stick.Down, GetJoyAxis(device, (int)stick.Across), GetJoyAxis(device, (int)stick.Down)))
            .Concat(Enumerable.Range(0, StickReading.Sticks.Count).Select(Sticks.Binding).Where(stick => pushed[stick] != default));
    }

    /// <summary>How far the two sticks of <paramref name="device"/> are pushed.</summary>
    /// <param name="device">Godot's number for the controller.</param>
    public Sticks PushOf(int device)
    {
        (int X, int Y) Of(JoyAxis across, JoyAxis down) => options.Stick.Push(GetJoyAxis(device, (int)across), GetJoyAxis(device, (int)down));
        return new Sticks(Of(JoyAxis.LeftX, JoyAxis.LeftY), Of(JoyAxis.RightX, JoyAxis.RightY));
    }

    /// <summary>Whether a binding is of a stick pushed one way, not of another axis, as a trigger is, or of a button.</summary>
    /// <param name="button">The binding (<see cref="Options.Bindings"/>).</param>
    private static bool IsStickBinding(string button) => button.StartsWith("axis:", StringComparison.Ordinal)
        && StickReading.IsStickAxis(int.Parse(button["axis:".Length..^1], System.Globalization.CultureInfo.InvariantCulture));

    /// <summary><paramref name="device"/> as Godot gives it, read through the layout kept for its kind where there is one.</summary>
    /// <param name="device">Godot's number for the controller.</param>
    private IPadState Pad(int device)
    {
        var given = new GodotPad(device);
        return options.Layouts.TryGetValue(IdOf(device), out Dictionary<string, PadSource>? layout)
            ? new LaidOutPad(given, layout, options.Stick.Deadzone)
            : given;
    }

    /// <summary>
    /// <paramref name="device"/>, read as <paramref name="pad"/> (<see cref="Pad"/>), with its face buttons where they
    /// lie: a layout already takes each control from where it lies; otherwise its face buttons are swapped back where
    /// Godot reads them by their letters and its name does not say they lie where they are printed (<see cref="FaceButtons.Mirrored"/>).
    /// </summary>
    /// <param name="device">Godot's number for the controller.</param>
    /// <param name="pad">Its buttons and axes, already read through its layout where it has one.</param>
    private IPadState Placed(int device, IPadState pad) =>
        options.Layouts.ContainsKey(IdOf(device)) || !FaceButtons.Mirrored(FaceButtons.ReadByLetter, Godot.Input.GetJoyName(device))
            ? pad
            : new FacedPad(pad);
}

/// <summary>A controller as Godot gives it: what <see cref="ControllerInput"/> passes through, and what a layout is made from.</summary>
/// <param name="controller">Godot's number for the controller.</param>
public sealed class GodotPad(int controller) : IPadState
{
    /// <inheritdoc/>
    public bool IsPressed(int button) => Godot.Input.IsJoyButtonPressed(controller, (JoyButton)button);

    /// <inheritdoc/>
    public bool IsRawPressed(int button) => RawButtons.IsDown(controller, button);

    /// <inheritdoc/>
    public float Axis(int axis) => Godot.Input.GetJoyAxis(controller, (JoyAxis)axis);
}
