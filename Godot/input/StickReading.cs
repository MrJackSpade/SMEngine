using Godot;

namespace Engine.Input;

/// <summary>
/// How a controller's stick is read as directions (#4747): as one push, a way and how far, and not as two axes each
/// past a mark of its own, by which a stick pushed full one way and a little the other would read as a diagonal. The
/// push counts once it reaches <see cref="Deadzone"/> of the stick's reach, measured round the middle; it is a
/// diagonal only within <see cref="Diagonal"/> degrees about the middle way between two directions, and else the
/// direction it is nearest.
/// </summary>
/// <param name="Deadzone">How far, of its whole reach, the stick is pushed before it reads as any direction.</param>
/// <param name="Diagonal">How wide, in degrees, each diagonal is: from none, where the stick is never a diagonal, to 90, where it is one but straight along a direction.</param>
public readonly record struct StickReading(float Deadzone, float Diagonal)
{
    /// <summary>
    /// How far a stick is pushed, across and down, each in 256ths of its reach (<see cref="Input.Sticks"/>); (0, 0) where the
    /// push does not reach <see cref="Deadzone"/>.
    /// </summary>
    /// <param name="across">How far across it is pushed, from -1 to 1.</param>
    /// <param name="down">How far down it is pushed, from -1 to 1.</param>
    public (int X, int Y) Push(float across, float down) => MathF.Sqrt(across * across + down * down) < Deadzone
        ? (0, 0)
        : ((int)MathF.Round(Math.Clamp(across, -1f, 1f) * 256), (int)MathF.Round(Math.Clamp(down, -1f, 1f) * 256));

    /// <summary>
    /// The stick read with Godot's own deadzone for an action, a fifth of the reach (<c>InputMap.AddAction</c>'s), and
    /// each diagonal as wide as each direction, an eighth of the round.
    /// </summary>
    public static StickReading Standard { get; } = new(0.2f, 45);

    /// <summary>The axes of the controllers' sticks, across and down, by Godot's numbering: the left stick's and the right's.</summary>
    public static IReadOnlyList<(JoyAxis Across, JoyAxis Down)> Sticks { get; } =
        [(JoyAxis.LeftX, JoyAxis.LeftY), (JoyAxis.RightX, JoyAxis.RightY)];

    /// <summary>Whether <paramref name="axis"/> is one of a stick's, read by its stick and not by itself.</summary>
    /// <param name="axis">Godot's number for the axis.</param>
    public static bool IsStickAxis(int axis) => Sticks.Any(stick => (int)stick.Across == axis || (int)stick.Down == axis);

    /// <summary>The number of the stick <paramref name="button"/> is one way of, as <see cref="Input.Sticks.Binding"/> counts them; none for a binding of anything else.</summary>
    /// <param name="button">The binding, as the devices write it.</param>
    public static int? StickOf(string button)
    {
        for (int stick = 0; stick < Sticks.Count; stick++)
        {
            (JoyAxis across, JoyAxis down) = Sticks[stick];
            if (new[] { across, down }.Any(axis => button == Core.Options.AxisButton((int)axis, true) || button == Core.Options.AxisButton((int)axis, false)))
                return stick;
        }

        return null;
    }

    /// <summary>The ways a stick pushed to (<paramref name="across"/>, <paramref name="down"/>) reads as, each an axis's binding (<see cref="Core.Options.AxisButton"/>).</summary>
    /// <param name="acrossAxis">The stick's axis across.</param>
    /// <param name="downAxis">The stick's axis down.</param>
    /// <param name="across">How far it is pushed across, from -1, all the way left, to 1.</param>
    /// <param name="down">How far it is pushed down, from -1, all the way up, to 1.</param>
    public IEnumerable<string> Ways(JoyAxis acrossAxis, JoyAxis downAxis, float across, float down)
    {
        if (MathF.Sqrt(across * across + down * down) < Deadzone || (across == 0 && down == 0))
            yield break;

        // Degrees from straight across, the same in each quarter.
        float fromAcross = MathF.Atan2(MathF.Abs(down), MathF.Abs(across)) * 180 / MathF.PI;
        float half = Diagonal / 2;
        if (across != 0 && fromAcross <= 45 + half)
            yield return Core.Options.AxisButton((int)acrossAxis, across > 0);
        if (down != 0 && fromAcross > 45 - half)
            yield return Core.Options.AxisButton((int)downAxis, down > 0);
    }
}
