namespace Engine.Input;

/// <summary>
/// What the player did in one update, before a control scheme says what they meant by it (<see cref="ControlSchemes"/>): the
/// schemes' inputs that are down and those newly pressed, by name, the devices' buttons that went down, the pointer, the
/// fingers and how far the inputs on sticks are pushed. A recording is made of these, so that one played again goes through the scheme again.
/// </summary>
/// <param name="Down">The inputs down, by name.</param>
/// <param name="Pressed">The inputs newly pressed since the update before, by name.</param>
/// <param name="ButtonsPressed">The devices' buttons that went down, in the order they did, each as a binding writes it.</param>
/// <param name="Pointer">The pointer.</param>
/// <param name="Touches">The fingers on a touch screen.</param>
/// <param name="Pushes">How far each input a whole stick is on is pushed, by its name; one let go is left out.</param>
public sealed record InputSample(
    IReadOnlySet<string> Down, IReadOnlySet<string> Pressed, IReadOnlyList<string> ButtonsPressed, Pointer Pointer, IReadOnlyList<Touch> Touches,
    IReadOnlyDictionary<string, Push> Pushes)
{
    /// <summary>Those of <see cref="Pressed"/> that were down in the update before too, let go and pressed again between the two (<see cref="IInputSource.TakeInputsPressedAgain"/>).</summary>
    public IReadOnlySet<string> PressedAgain { get; init; } = new HashSet<string>();

    /// <summary>No input pushed.</summary>
    public static IReadOnlyDictionary<string, Push> NoPushes { get; } = new Dictionary<string, Push>();

    /// <summary>What the player did with no stick, as a recorded movie's is.</summary>
    /// <param name="down">The inputs down, by name.</param>
    /// <param name="pressed">The inputs newly pressed since the update before, by name.</param>
    /// <param name="buttonsPressed">The devices' buttons that went down, in the order they did, each as a binding writes it.</param>
    /// <param name="pointer">The pointer.</param>
    /// <param name="touches">The fingers on a touch screen.</param>
    public InputSample(IReadOnlySet<string> down, IReadOnlySet<string> pressed, IReadOnlyList<string> buttonsPressed, Pointer pointer, IReadOnlyList<Touch> touches)
        : this(down, pressed, buttonsPressed, pointer, touches, NoPushes)
    {
    }

    /// <summary>Nothing down, and nothing pressed.</summary>
    public static InputSample None { get; } = new(new HashSet<string>(), new HashSet<string>(), [], Pointer.None, []);
}
