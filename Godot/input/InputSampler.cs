namespace Engine.Input;

/// <summary>
/// Makes each update's <see cref="InputSample"/>. It asks its source once per update, and from what was down in the
/// update before, and what was let go and pressed again since, works out what is newly pressed. Nothing else reads the player's devices.
/// </summary>
public sealed class InputSampler
{
    /// <summary>Where the inputs come from.</summary>
    private readonly IInputSource _source;

    /// <summary>The inputs that were down in the update before.</summary>
    private IReadOnlySet<string> _downLastUpdate = new HashSet<string>();

    /// <summary>A sampler reading <paramref name="source"/>.</summary>
    /// <param name="source">Where the inputs come from: the player's devices or a recording.</param>
    public InputSampler(IInputSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <summary>What the player does in this update with the inputs of <paramref name="schemes"/>. Called once per update, by the game loop.</summary>
    /// <param name="schemes">The schemes the session is played with, which say what the inputs are.</param>
    public InputSample Sample(ControlSchemes schemes)
    {
        IReadOnlySet<string> down = _source.TakeInputsDown(schemes);
        IReadOnlySet<string> again = _source.TakeInputsPressedAgain(schemes);
        var pressed = down.Where(input => !_downLastUpdate.Contains(input) || again.Contains(input)).ToHashSet();
        _downLastUpdate = new HashSet<string>(down);
        return new InputSample(down, pressed, _source.TakeButtonsPressed(), _source.TakePointer(), _source.TakeTouches(), _source.TakePushes(schemes))
        {
            PressedAgain = again,
        };
    }
}
