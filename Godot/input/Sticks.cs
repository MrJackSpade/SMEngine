namespace Engine.Input;

/// <summary>
/// How far the two sticks of the controller played on are pushed, in 256ths of their reach: each from -256 to 256 across
/// and down, and (0, 0) within the deadzone or with no controller. It is the devices' alone: what plays is told of a push by
/// the input the player has the stick on (<see cref="ControlSchemes.PushesGivenBy"/>), and then by the intent.
/// </summary>
/// <param name="Left">The left stick's push, across, more than nothing to the right, and down, more than nothing downward.</param>
/// <param name="Right">The right stick's, the same.</param>
public readonly record struct Sticks((int X, int Y) Left, (int X, int Y) Right)
{
    /// <summary>Both sticks let go.</summary>
    public static Sticks None => default;

    /// <summary>What a binding of a whole stick begins with, before its number.</summary>
    private const string Prefix = "stick:";

    /// <summary>The binding of a whole stick, as an input that takes one is bound (<see cref="Engine.Shared.SchemeInputKind.Stick"/>); its four ways are bindings of their own.</summary>
    /// <param name="stick">The stick's number: 0 for the left, 1 for the right.</param>
    public static string Binding(int stick) => $"{Prefix}{stick}";

    /// <summary>The number of the stick <paramref name="button"/> binds whole; none for any other binding.</summary>
    /// <param name="button">The binding, as the options or a scheme writes it.</param>
    public static int? NumberOf(string button)
    {
        ArgumentNullException.ThrowIfNull(button);
        return button switch { Prefix + "0" => 0, Prefix + "1" => 1, _ => null };
    }

    /// <summary>How far the stick <paramref name="button"/> binds whole is pushed; (0, 0) for any other binding.</summary>
    /// <param name="button">The binding, as the options or a scheme writes it.</param>
    public (int X, int Y) this[string button] => NumberOf(button) switch { 0 => Left, 1 => Right, _ => default };
}
