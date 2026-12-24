namespace Engine.Input;

/// <summary>The player's devices as a source of the control schemes' inputs: the buttons they hold (<see cref="DeviceInputSource"/>), by the player's buttons for each input (<see cref="InputMapping"/>).</summary>
/// <param name="devices">The devices, already told what to watch (<see cref="DeviceInputSource.Watch"/>) before they are first asked.</param>
public sealed class MappedDevices(DeviceInputSource devices) : IInputSource
{
    /// <inheritdoc/>
    public IReadOnlySet<string> TakeInputsDown(ControlSchemes schemes)
    {
        ArgumentNullException.ThrowIfNull(schemes);
        return schemes.InputsGivenBy(devices.TakeButtonsDown());
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> TakeButtonsPressed() => devices.TakeButtonsPressed();

    /// <inheritdoc/>
    public Pointer TakePointer() => devices.TakePointer();

    /// <inheritdoc/>
    public IReadOnlyList<Touch> TakeTouches() => devices.TakeTouches();

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, Push> TakePushes(ControlSchemes schemes)
    {
        ArgumentNullException.ThrowIfNull(schemes);
        return schemes.PushesGivenBy(devices.TakeSticks());
    }

    /// <inheritdoc/>
    public void Feel(Rumble rumble) => devices.Feel(rumble);
}
