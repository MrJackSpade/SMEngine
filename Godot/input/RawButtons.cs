using Godot;

namespace Engine.Input;

/// <summary>
/// The controllers' buttons that come by the controller's own numbers alone (#5679): those of a controller Godot has a
/// layout for that the layout does not use. Our Godot tells of every button of a controller going down or up, with
/// whether the layout uses it (<see cref="InputEventJoypadRawButton"/>), and what is done with it is decided here: one the
/// layout uses comes as Godot's button or axis too, and so does every button of a controller with no layout, so neither is
/// kept.
/// </summary>
public static class RawButtons
{
    /// <summary>For each controller, by Godot's number for it, its buttons that are down, by its own numbers.</summary>
    private static readonly Dictionary<int, HashSet<int>> _down = [];

    /// <summary>Whether a button comes by the controller's own number alone.</summary>
    /// <param name="known">Whether Godot has a layout for the controller.</param>
    /// <param name="mapped">Whether that layout uses the button.</param>
    public static bool IsAlone(bool known, bool mapped) => known && !mapped;

    /// <summary>Whether a controller's button is down that comes by its own number alone.</summary>
    /// <param name="controller">Godot's number for the controller.</param>
    /// <param name="button">The controller's own number for the button.</param>
    public static bool IsDown(int controller, int button) => _down.TryGetValue(controller, out HashSet<int>? down) && down.Contains(button);

    /// <summary>Notes a button going down or up, if it comes by its own number alone.</summary>
    /// <param name="event">What Godot tells of the button.</param>
    internal static void Note(InputEventJoypadRawButton @event)
    {
        if (!IsAlone(Godot.Input.IsJoyKnown(@event.Device), @event.Mapped))
            return;
        if (!_down.TryGetValue(@event.Device, out HashSet<int>? down))
            _down[@event.Device] = down = [];
        if (@event.Pressed)
            down.Add(@event.Button);
        else
            down.Remove(@event.Button);
    }

    /// <summary>Holds no button of <paramref name="controller"/> down, as it comes or goes.</summary>
    /// <param name="controller">Godot's number for the controller.</param>
    internal static void Forget(int controller) => _down.Remove(controller);

    /// <summary>Holds no button down, as Godot does once it stops reading the controllers.</summary>
    internal static void ForgetAll() => _down.Clear();
}
