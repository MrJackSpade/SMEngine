using Engine.Core;
using Engine.Json;

namespace Engine.Input;

/// <summary>
/// What gives one control of a laid-out controller (#4753): a button of the controller as Godot gives it
/// (<c>pad:10</c>), one that comes by the controller's own number alone (<c>raw:7</c>, <see cref="RawButtons"/>), or one of
/// its axes pushed one way (<c>axis:5+</c>) from where it rests.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Pascal)]
[Engine.Shared.NotForMods("The player's options hold it.")]
public sealed partial record PadSource
{
    /// <summary>A source read from a file, filled by <c>Deserialize</c>.</summary>
    public PadSource()
    {
    }

    /// <summary>The source <paramref name="input"/>, at rest at <paramref name="rest"/>.</summary>
    /// <param name="input">The controller's input, as a binding writes it, such as "pad:3" or "axis:2+".</param>
    /// <param name="rest">Where an axis rests, from -1 to 1; 0 for a button.</param>
    public PadSource(string input, float rest = 0)
    {
        Input = input;
        Rest = rest;
    }

    /// <summary>The controller's input read, as a binding writes it, such as "pad:3" or "axis:2+".</summary>
    public string Input { get; set; } = "";

    /// <summary>Where the input rests, as the controller reports it untouched.</summary>
    public float Rest { get; set; }
}

/// <summary>
/// A controller read through the layout the player made for it (#4753): the translation between what Godot gives
/// and what the game reads. Each control the layout names, by the binding of the standard controller it is
/// (<c>pad:9</c>, <c>axis:4</c>), is read from what gives it (<see cref="PadSource"/>); a control it does not name
/// is never pressed and rests at nothing, so what the controller gives that the layout does not take reads as
/// nothing. A button is pressed by its source pressed, or by its source's axis pushed at least the deadzone of its
/// reach from rest; a stick's axis is its source's axis from rest, turned round where the source is its minus way;
/// a trigger is its source's push from rest over its reach, or the whole of it by a button.
/// </summary>
public sealed class LaidOutPad : IPadState
{
    /// <summary>The controller as Godot gives it.</summary>
    private readonly IPadState _given;

    /// <summary>What gives each control of the standard controller, by the control's binding.</summary>
    private readonly IReadOnlyDictionary<string, PadSource> _layout;

    /// <summary>How far an axis that gives a button is pushed, of its reach from rest, before the button is pressed.</summary>
    private readonly float _deadzone;

    /// <summary>Reads <paramref name="given"/>, the controller as Godot gives it, through <paramref name="layout"/>, a button from an axis pressed once pushed <paramref name="deadzone"/>.</summary>
    /// <param name="given">The controller as Godot gives it.</param>
    /// <param name="layout">What gives each control, by the control's binding; a control not in it is never pressed.</param>
    /// <param name="deadzone">The share of its reach from rest, from 0 to 1.</param>
    public LaidOutPad(IPadState given, IReadOnlyDictionary<string, PadSource> layout, float deadzone)
    {
        _given = given ?? throw new ArgumentNullException(nameof(given));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _deadzone = deadzone;
    }

    /// <inheritdoc/>
    public bool IsPressed(int button)
    {
        if (!_layout.TryGetValue($"pad:{button}", out PadSource? source))
            return false;
        float pushed = Push(source);
        return pushed > 0 && pushed >= _deadzone;
    }

    /// <summary>None is: a button the layout takes is the control it gives, and one it does not take reads as nothing.</summary>
    /// <param name="button">The controller's own number for the button.</param>
    public bool IsRawPressed(int button) => false;

    /// <inheritdoc/>
    public float Axis(int axis)
    {
        if (!_layout.TryGetValue($"axis:{axis}", out PadSource? source))
            return 0;
        if (!StickReading.IsStickAxis(axis) || Read(source) is not (SourceKind.Axis, int given, int way))
            return Push(source);
        return Math.Clamp((_given.Axis(given) - source.Rest) * way, -1, 1);
    }

    /// <summary>How far <paramref name="source"/> is pushed, from nothing to one: a button pressed whole; an axis its push its way from rest, over its reach that way.</summary>
    /// <param name="source">What gives the control.</param>
    private float Push(PadSource source)
    {
        (SourceKind kind, int number, int way) = Read(source);
        if (kind != SourceKind.Axis)
            return (kind == SourceKind.Raw ? _given.IsRawPressed(number) : _given.IsPressed(number)) ? 1 : 0;
        float reach = way > 0 ? 1 - source.Rest : 1 + source.Rest;
        return reach > 0 ? Math.Clamp((_given.Axis(number) - source.Rest) * way / reach, 0, 1) : 0;
    }

    /// <summary>What gives a control: a button by Godot's number, a button by the controller's own alone, or an axis.</summary>
    private enum SourceKind
    {
        /// <summary>A button, by Godot's number.</summary>
        Button,

        /// <summary>A button that comes by the controller's own number alone (<see cref="RawButtons"/>).</summary>
        Raw,

        /// <summary>An axis pushed one way.</summary>
        Axis,
    }

    /// <summary>What <paramref name="source"/> names: its kind, its number, and an axis's way, plus or minus one.</summary>
    /// <param name="source">What gives a control, as the layout writes it.</param>
    /// <returns>A button's way is plus one, and says nothing.</returns>
    /// <exception cref="InvalidDataException">The source is not written as a button or an axis pushed one way.</exception>
    private static (SourceKind Kind, int Number, int Way) Read(PadSource source)
    {
        if (Options.RawButtonOf(source.Input) is int raw)
            return (SourceKind.Raw, raw, 1);
        string[] parts = source.Input.Split(':', 2);
        if (parts.Length == 2 && parts[0] == "pad" && int.TryParse(parts[1], out int button) && button >= 0)
            return (SourceKind.Button, button, 1);
        if (parts.Length == 2 && parts[0] == "axis" && parts[1].Length >= 2 && parts[1][^1] is '+' or '-'
            && int.TryParse(parts[1][..^1], out int axis) && axis >= 0)
        {
            return (SourceKind.Axis, axis, parts[1][^1] == '+' ? 1 : -1);
        }

        throw new InvalidDataException($"The layout's source \"{source.Input}\" is not \"pad:\" or \"raw:\" and a button's number, or \"axis:\", an axis's number and \"+\" or \"-\".");
    }
}
